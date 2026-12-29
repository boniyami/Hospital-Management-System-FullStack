using System.Data;
using Dapper;
using HMS.Data.Entities;
using Hospital_Management_API.Models.DTOs;
using Microsoft.Data.SqlClient;

namespace HMS.Services
{
    public class PatientOutstandingDuesResult
    {
        public decimal UnpaidBillDue { get; set; }
        public decimal UnbilledChargesDue { get; set; }
        public decimal TotalRemainingBalance => UnpaidBillDue + UnbilledChargesDue;
        public List<string> UnpaidBillCodes { get; set; } = new();
        public List<string> UnbilledChargeDescriptions { get; set; } = new();
    }

    public class HospitalBillingHelper
    {
        private readonly string _connectionString;

        public HospitalBillingHelper(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("con")!;
        }

        public static decimal ResolveDailyRate(decimal? snapshotRate, decimal? bedDailyCharge, decimal? roomDailyCharge)
        {
            if (snapshotRate.HasValue && snapshotRate.Value > 0)
                return snapshotRate.Value;
            if (bedDailyCharge.HasValue && bedDailyCharge.Value > 0)
                return bedDailyCharge.Value;
            if (roomDailyCharge.HasValue && roomDailyCharge.Value > 0)
                return roomDailyCharge.Value;
            return 0m;
        }

        public static decimal ResolveDailyRate(decimal? bedDailyCharge, decimal? roomDailyCharge)
            => ResolveDailyRate(null, bedDailyCharge, roomDailyCharge);

        public static int CalculateStayDays(DateTime admissionDate, DateTime endDate)
        {
            var days = (int)(endDate.Date - admissionDate.Date).TotalDays;
            return Math.Max(1, days);
        }

        public static string BuildAdmissionChargeDescription(
            string roomType,
            string roomNumber,
            string bedNumber,
            int days,
            decimal dailyRate,
            string? segmentStatus = null,
            bool isExtraDays = false)
        {
            var prefix = isExtraDays ? "Additional Stay: " : "";
            var tag = !string.IsNullOrWhiteSpace(segmentStatus) ? $"{segmentStatus} · " : "";
            var desc = $"{prefix}{roomType} Room {roomNumber} / Bed {bedNumber} ({tag}{days} Day(s) @ ৳{dailyRate:0.##}/day)";
            return desc.Length > 200 ? desc[..200] : desc;
        }

        public async Task<string> GenerateUniqueBillCodeAsync(SqlConnection conn, SqlTransaction? tx = null, string prefix = "BILL")
        {
            for (int attempt = 0; attempt < 10; attempt++)
            {
                var candidate = $"{prefix}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
                var exists = await conn.ExecuteScalarAsync<int>(
                    "SELECT COUNT(1) FROM Bills WHERE BillCode = @Code",
                    new { Code = candidate },
                    tx);
                if (exists == 0)
                    return candidate;
            }
            return $"{prefix}-{DateTime.UtcNow:HHmmssfff}";
        }

        public async Task<string> GenerateUniquePaymentCodeAsync(SqlConnection conn, SqlTransaction? tx = null)
        {
            for (int attempt = 0; attempt < 10; attempt++)
            {
                var candidate = $"PAY-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
                var exists = await conn.ExecuteScalarAsync<int>(
                    "SELECT COUNT(1) FROM Payments WHERE PaymentCode = @Code",
                    new { Code = candidate },
                    tx);
                if (exists == 0)
                    return candidate;
            }
            return $"PAY-{DateTime.UtcNow:HHmmssfff}";
        }

        /// <summary>
        /// Computes all room/bed stay segments for a patient (optionally filtered to the transfer chain
        /// containing <paramref name="chainAllocationId"/>) without creating any automatic Bills.
        /// Already-paid/settled segments are accurately excluded from unbilled quantities.
        /// </summary>
        public async Task<List<AdmissionSegmentDto>> GetAdmissionSegmentsAsync(
            SqlConnection conn,
            int patientId,
            SqlTransaction? tx = null,
            int? chainAllocationId = null,
            DateTime? activeAsOfDate = null,
            bool useExpectedDateIfFuture = true)
        {
            var rawRows = (await conn.QueryAsync<(
                int AllocationId,
                int? ParentAllocationId,
                int BedId,
                string BedNumber,
                decimal? BedDailyCharge,
                string RoomNumber,
                string RoomType,
                decimal? RoomDailyCharge,
                decimal? DailyRate,
                DateTime AdmissionDate,
                DateTime? ExpectedDischargeDate,
                DateTime? ActualDischargeDate,
                string Status,
                bool IsPaid,
                DateTime? PaidAt)>(
                @"SELECT ba.AllocationId, ba.ParentAllocationId, ba.BedId,
                         b.BedNumber, b.DailyChargeAmount AS BedDailyCharge,
                         r.RoomNumber, r.RoomType, r.DailyChargeAmount AS RoomDailyCharge,
                         ba.DailyRate,
                         ba.AdmissionDate, ba.ExpectedDischargeDate, ba.ActualDischargeDate,
                         ba.Status, ba.IsPaid, ba.PaidAt
                  FROM BedAllocations ba
                  INNER JOIN Beds b ON ba.BedId = b.BedId
                  INNER JOIN Rooms r ON b.RoomId = r.RoomId
                  WHERE ba.PatientId = @PatientId
                    AND ba.Status IN ('Active', 'Transferred', 'Discharged')
                  ORDER BY ba.AdmissionDate ASC, ba.AllocationId ASC",
                new { PatientId = patientId },
                tx)).ToList();

            if (!rawRows.Any())
                return new List<AdmissionSegmentDto>();

            // Filter down to the continuous transfer episode if a specific allocation chain is requested
            if (chainAllocationId.HasValue)
            {
                var byId = rawRows.ToDictionary(r => r.AllocationId);
                var childrenMap = rawRows
                    .Where(r => r.ParentAllocationId.HasValue)
                    .GroupBy(r => r.ParentAllocationId!.Value)
                    .ToDictionary(g => g.Key, g => g.Select(x => x.AllocationId).ToList());

                var chainIds = new HashSet<int>();
                var queue = new Queue<int>();
                if (byId.ContainsKey(chainAllocationId.Value))
                {
                    queue.Enqueue(chainAllocationId.Value);
                    chainIds.Add(chainAllocationId.Value);
                }

                while (queue.Count > 0)
                {
                    var curId = queue.Dequeue();
                    if (byId.TryGetValue(curId, out var cur) && cur.ParentAllocationId.HasValue && chainIds.Add(cur.ParentAllocationId.Value))
                    {
                        queue.Enqueue(cur.ParentAllocationId.Value);
                    }
                    if (childrenMap.TryGetValue(curId, out var kids))
                    {
                        foreach (var k in kids)
                        {
                            if (chainIds.Add(k))
                                queue.Enqueue(k);
                        }
                    }
                }

                if (chainIds.Count > 0)
                {
                    rawRows = rawRows.Where(r => chainIds.Contains(r.AllocationId)).ToList();
                }
            }

            var allocIds = rawRows.Select(r => r.AllocationId).ToArray();
            var billAggs = (await conn.QueryAsync<(
                int AllocationId,
                int BilledDays,
                decimal BilledAmount,
                int PaidDays,
                decimal PaidAmount,
                string? LatestBillCode)>(
                @"SELECT bi.ReferenceId AS AllocationId,
                         ISNULL(SUM(bi.Quantity), 0) AS BilledDays,
                         ISNULL(SUM(bi.Amount), 0) AS BilledAmount,
                         ISNULL(SUM(CASE WHEN b.Status = 'Paid' THEN bi.Quantity ELSE 0 END), 0) AS PaidDays,
                         ISNULL(SUM(CASE WHEN b.Status = 'Paid' THEN bi.Amount ELSE 0 END), 0) AS PaidAmount,
                         MAX(b.BillCode) AS LatestBillCode
                  FROM BillItems bi
                  INNER JOIN Bills b ON bi.BillId = b.BillId
                  WHERE b.Status <> 'Cancelled'
                    AND bi.ItemType = 'RoomCharge'
                    AND bi.ReferenceId IN @Ids
                  GROUP BY bi.ReferenceId",
                new { Ids = allocIds },
                tx)).ToDictionary(x => x.AllocationId);

            var segments = new List<AdmissionSegmentDto>();
            foreach (var alloc in rawRows)
            {
                var rate = ResolveDailyRate(alloc.DailyRate, alloc.BedDailyCharge, alloc.RoomDailyCharge);
                bool isClosed = !string.Equals(alloc.Status, "Active", StringComparison.OrdinalIgnoreCase);

                DateTime effectiveEnd = isClosed
                    ? (alloc.ActualDischargeDate ?? DateTime.Now)
                    : (activeAsOfDate ??
                        (useExpectedDateIfFuture && alloc.ExpectedDischargeDate.HasValue && alloc.ExpectedDischargeDate.Value.Date > DateTime.Today
                            ? alloc.ExpectedDischargeDate.Value
                            : DateTime.Now));

                var totalDays = CalculateStayDays(alloc.AdmissionDate, effectiveEnd);
                var totalCharge = rate > 0m ? totalDays * rate : 0m;

                billAggs.TryGetValue(alloc.AllocationId, out var agg);
                int billedDays = agg.BilledDays;
                decimal billedAmount = agg.BilledAmount;
                int paidDays = agg.PaidDays;
                decimal paidAmount = agg.PaidAmount;

                // Deduplicate already-paid or already-billed segments cleanly
                bool closedAndFlaggedPaid = isClosed && alloc.IsPaid;
                int unbilledDays;
                if (rate <= 0m || closedAndFlaggedPaid)
                {
                    unbilledDays = 0;
                    if (closedAndFlaggedPaid && paidDays < totalDays)
                    {
                        paidDays = totalDays;
                        paidAmount = totalCharge;
                    }
                }
                else
                {
                    int coveredDays = Math.Max(billedDays, paidDays);
                    unbilledDays = Math.Max(0, totalDays - coveredDays);
                }

                decimal unbilledAmount = unbilledDays * rate;

                string settlementStatus;
                if (rate <= 0m)
                {
                    settlementStatus = "No Charge";
                }
                else if (closedAndFlaggedPaid || (unbilledDays == 0 && paidDays >= totalDays && paidDays > 0))
                {
                    settlementStatus = "Paid";
                }
                else if (unbilledDays == 0 && billedDays > 0)
                {
                    settlementStatus = "Billed";
                }
                else if (billedDays > 0)
                {
                    settlementStatus = "Partially Billed";
                }
                else
                {
                    settlementStatus = "Unbilled";
                }

                segments.Add(new AdmissionSegmentDto
                {
                    AllocationId = alloc.AllocationId,
                    ParentAllocationId = alloc.ParentAllocationId,
                    BedId = alloc.BedId,
                    BedNumber = alloc.BedNumber,
                    RoomNumber = alloc.RoomNumber,
                    RoomType = alloc.RoomType,
                    AdmissionDate = alloc.AdmissionDate,
                    EndDate = isClosed ? alloc.ActualDischargeDate : null,
                    TotalDays = totalDays,
                    DailyRate = rate,
                    TotalCharge = totalCharge,
                    BilledDays = billedDays,
                    BilledAmount = billedAmount,
                    PaidDays = paidDays,
                    PaidAmount = paidAmount,
                    UnbilledDays = unbilledDays,
                    UnbilledAmount = unbilledAmount,
                    Status = alloc.Status,
                    SettlementStatus = settlementStatus,
                    BillCode = agg.LatestBillCode,
                    IsPaid = string.Equals(settlementStatus, "Paid", StringComparison.OrdinalIgnoreCase)
                });
            }

            return segments;
        }

        public async Task RecalculateBillTotalsAsync(SqlConnection conn, SqlTransaction? tx, int billId)
        {
            var bill = await conn.QueryFirstOrDefaultAsync<(
                int BillId,
                string BillType,
                decimal DiscountAmount,
                decimal VatAmount,
                decimal PaidAmount,
                string Status)>(
                @"SELECT BillId, BillType, DiscountAmount, VatAmount, PaidAmount, Status
                  FROM Bills
                  WHERE BillId = @BillId",
                new { BillId = billId },
                tx);

            if (bill.BillId == 0 || string.Equals(bill.Status, "Cancelled", StringComparison.OrdinalIgnoreCase))
                return;

            var subTotal = await conn.ExecuteScalarAsync<decimal>(
                "SELECT ISNULL(SUM(Amount), 0) FROM BillItems WHERE BillId = @BillId",
                new { BillId = billId },
                tx);

            var itemTypes = (await conn.QueryAsync<string>(
                "SELECT DISTINCT ItemType FROM BillItems WHERE BillId = @BillId",
                new { BillId = billId },
                tx)).ToList();

            string effectiveBillType = bill.BillType;
            if (itemTypes.Count > 1)
            {
                effectiveBillType = BillType.Combined.ToString();
            }
            else if (itemTypes.Count == 1)
            {
                effectiveBillType = itemTypes[0] switch
                {
                    "Consultation" => BillType.Appointment.ToString(),
                    "LabTest" => BillType.LabTest.ToString(),
                    "RoomCharge" => BillType.Admission.ToString(),
                    "Medicine" => BillType.Pharmacy.ToString(),
                    _ => bill.BillType
                };
            }

            var totalAmount = Math.Max(0m, subTotal - bill.DiscountAmount + bill.VatAmount);
            var dueAmount = Math.Max(0m, totalAmount - bill.PaidAmount);
            var status = dueAmount <= 0m
                ? BillStatus.Paid.ToString()
                : (bill.PaidAmount > 0m ? BillStatus.PartiallyPaid.ToString() : BillStatus.Unpaid.ToString());

            await conn.ExecuteAsync(
                @"UPDATE Bills
                  SET SubTotal = @SubTotal,
                      TotalAmount = @TotalAmount,
                      DueAmount = @DueAmount,
                      BillType = @BillType,
                      Status = @Status
                  WHERE BillId = @BillId",
                new
                {
                    BillId = billId,
                    SubTotal = subTotal,
                    TotalAmount = totalAmount,
                    DueAmount = dueAmount,
                    BillType = effectiveBillType,
                    Status = status
                },
                tx);
        }

        public async Task SyncSourceChargesOnBillPaidAsync(SqlConnection conn, SqlTransaction? tx, int billId)
        {
            // 1. Mark any linked Appointments as Paid
            await conn.ExecuteAsync(
                @"UPDATE a
                  SET a.IsPaid = 1
                  FROM Appointments a
                  INNER JOIN BillItems bi ON bi.ItemType = 'Consultation' AND bi.ReferenceId = a.AppointmentId
                  WHERE bi.BillId = @BillId AND a.IsPaid = 0;",
                new { BillId = billId },
                tx);

            // 2. Mark any linked LabOrders as Paid when all non-cancelled items are covered by Paid bills
            await conn.ExecuteAsync(
                @"UPDATE lo
                  SET lo.IsPaid = 1
                  FROM LabOrders lo
                  WHERE lo.IsPaid = 0
                    AND EXISTS (
                        SELECT 1
                        FROM LabOrderItems loi
                        INNER JOIN BillItems bi ON bi.ItemType = 'LabTest' AND bi.ReferenceId = loi.LabOrderItemId
                        WHERE loi.LabOrderId = lo.LabOrderId AND bi.BillId = @BillId
                    )
                    AND NOT EXISTS (
                        SELECT 1
                        FROM LabOrderItems loi2
                        WHERE loi2.LabOrderId = lo.LabOrderId
                          AND ISNULL(loi2.Status, '') <> 'Cancelled'
                          AND NOT EXISTS (
                              SELECT 1
                              FROM BillItems bi2
                              INNER JOIN Bills b2 ON bi2.BillId = b2.BillId
                              WHERE b2.Status = 'Paid'
                                AND bi2.ItemType = 'LabTest'
                                AND bi2.ReferenceId = loi2.LabOrderItemId
                          )
                    );",
                new { BillId = billId },
                tx);

            // 3. Mark any linked PharmacyOrderItems and roll up onto PharmacyOrders as Paid when covered by Paid bill
            await conn.ExecuteAsync(
                @"UPDATE poi
                  SET poi.PaidAmount = CASE WHEN poi.Subtotal - poi.DiscountAmount > poi.PaidAmount THEN poi.Subtotal - poi.DiscountAmount ELSE poi.PaidAmount END,
                      poi.IsPaid = 1,
                      poi.PaidAt = COALESCE(poi.PaidAt, SYSUTCDATETIME())
                  FROM PharmacyOrderItems poi
                  INNER JOIN PharmacyOrders po ON poi.PharmacyOrderId = po.PharmacyOrderId
                  INNER JOIN BillItems bi ON bi.BillId = @BillId AND bi.ItemType = 'Medicine'
                  WHERE poi.BillItemId = bi.BillItemId
                     OR (poi.BillItemId IS NULL AND bi.ReferenceId = poi.OrderItemId)
                     OR (poi.BillItemId IS NULL AND bi.ReferenceId = po.PharmacyOrderId
                         AND NOT EXISTS (SELECT 1 FROM PharmacyOrderItems p2 WHERE p2.BillItemId = bi.BillItemId));

                  UPDATE po
                  SET po.PaidAmount = CASE WHEN ISNULL(agg.TotalItemPaid, 0) > po.PaidAmount THEN ISNULL(agg.TotalItemPaid, 0) ELSE po.PaidAmount END,
                      po.IsPaid = CASE WHEN ISNULL(agg.UnpaidCount, 0) = 0 THEN 1 ELSE po.IsPaid END,
                      po.PaidAt = CASE WHEN ISNULL(agg.UnpaidCount, 0) = 0 THEN COALESCE(po.PaidAt, SYSUTCDATETIME()) ELSE po.PaidAt END,
                      po.Status = CASE WHEN po.Status IN ('Pending', 'Processing', 'Ready') THEN 'Delivered' ELSE po.Status END
                  FROM PharmacyOrders po
                  INNER JOIN (
                      SELECT poi.PharmacyOrderId,
                             SUM(poi.PaidAmount) AS TotalItemPaid,
                             SUM(CASE WHEN ISNULL(poi.IsPaid, 0) = 0 AND (poi.Subtotal - poi.DiscountAmount - poi.PaidAmount) > 0 THEN 1 ELSE 0 END) AS UnpaidCount
                      FROM PharmacyOrderItems poi
                      GROUP BY poi.PharmacyOrderId
                  ) agg ON agg.PharmacyOrderId = po.PharmacyOrderId
                  WHERE po.PharmacyOrderId IN (
                      SELECT DISTINCT poi2.PharmacyOrderId
                      FROM PharmacyOrderItems poi2
                      INNER JOIN BillItems bi ON bi.BillId = @BillId AND bi.ItemType = 'Medicine'
                      WHERE poi2.BillItemId = bi.BillItemId
                         OR (poi2.BillItemId IS NULL AND bi.ReferenceId = poi2.OrderItemId)
                         OR (poi2.BillItemId IS NULL AND bi.ReferenceId = poi2.PharmacyOrderId
                             AND NOT EXISTS (SELECT 1 FROM PharmacyOrderItems p2 WHERE p2.BillItemId = bi.BillItemId))
                  );",
                new { BillId = billId },
                tx);

            // 4. Mark linked BedAllocation stay segments as Paid when paid days cover stay days
            var allocRefs = (await conn.QueryAsync<(
                int AllocationId,
                DateTime AdmissionDate,
                DateTime? ExpectedDischargeDate,
                DateTime? ActualDischargeDate,
                string Status,
                int PaidDays)>(
                @"SELECT DISTINCT ba.AllocationId, ba.AdmissionDate, ba.ExpectedDischargeDate, ba.ActualDischargeDate, ba.Status,
                         ISNULL((
                             SELECT SUM(bi2.Quantity)
                             FROM BillItems bi2
                             INNER JOIN Bills b2 ON bi2.BillId = b2.BillId
                             WHERE b2.Status = 'Paid'
                               AND bi2.ItemType = 'RoomCharge'
                               AND bi2.ReferenceId = ba.AllocationId
                         ), 0) AS PaidDays
                  FROM BedAllocations ba
                  INNER JOIN BillItems bi ON bi.ItemType = 'RoomCharge' AND bi.ReferenceId = ba.AllocationId
                  WHERE bi.BillId = @BillId",
                new { BillId = billId },
                tx)).ToList();

            foreach (var ar in allocRefs)
            {
                bool isClosed = !string.Equals(ar.Status, "Active", StringComparison.OrdinalIgnoreCase);
                DateTime endDate = isClosed
                    ? (ar.ActualDischargeDate ?? DateTime.Now)
                    : (ar.ExpectedDischargeDate.HasValue && ar.ExpectedDischargeDate.Value.Date > DateTime.Today
                        ? ar.ExpectedDischargeDate.Value
                        : DateTime.Now);
                var stayDays = CalculateStayDays(ar.AdmissionDate, endDate);

                if (ar.PaidDays >= stayDays)
                {
                    await conn.ExecuteAsync(
                        @"UPDATE BedAllocations
                          SET IsPaid = 1,
                              PaidAt = COALESCE(PaidAt, SYSUTCDATETIME())
                          WHERE AllocationId = @AllocationId;",
                        new { ar.AllocationId },
                        tx);
                }
            }
        }

        public async Task<List<EligibleChargeItemDto>> GetEligibleChargesListAsync(
            SqlConnection conn,
            int patientId,
            SqlTransaction? tx = null,
            DateTime? activeAdmissionAsOf = null,
            bool useExpectedDateIfFuture = true)
        {
            var items = new List<EligibleChargeItemDto>();

            // 1. Eligible unbilled Appointments
            var eligibleAppointments = await conn.QueryAsync<(
                int AppointmentId,
                string AppointmentCode,
                DateTime AppointmentDate,
                string AppointmentType,
                string Status,
                decimal ConsultationFee,
                string DoctorName)>(
                @"SELECT a.AppointmentId, a.AppointmentCode, a.AppointmentDate, a.AppointmentType,
                         a.Status, a.ConsultationFee,
                         d.FirstName + ' ' + d.LastName AS DoctorName
                  FROM Appointments a
                  INNER JOIN Doctors d ON a.DoctorId = d.DoctorId
                  WHERE a.PatientId = @PatientId
                    AND a.IsPaid = 0
                    AND a.Status NOT IN ('Cancelled', 'NoShow')
                    AND a.ConsultationFee > 0
                    AND NOT EXISTS (
                        SELECT 1
                        FROM BillItems bi
                        INNER JOIN Bills b ON bi.BillId = b.BillId
                        WHERE b.Status <> 'Cancelled'
                          AND bi.ItemType = 'Consultation'
                          AND bi.ReferenceId = a.AppointmentId
                    )
                  ORDER BY a.AppointmentDate ASC, a.AppointmentId ASC",
                new { PatientId = patientId },
                tx);

            foreach (var appt in eligibleAppointments)
            {
                var typeLabel = string.Equals(appt.AppointmentType, "FollowUp", StringComparison.OrdinalIgnoreCase)
                    ? "Follow-Up Consultation"
                    : string.Equals(appt.AppointmentType, "Emergency", StringComparison.OrdinalIgnoreCase)
                        ? "Emergency Consultation"
                        : "Consultation Fee";

                var description = $"{typeLabel} - {appt.DoctorName} ({appt.AppointmentCode})";
                if (description.Length > 200)
                    description = description[..200];

                items.Add(new EligibleChargeItemDto
                {
                    SourceType = "Appointment",
                    ItemType = BillItemType.Consultation.ToString(),
                    ReferenceId = appt.AppointmentId,
                    LabOrderId = null,
                    SourceCode = appt.AppointmentCode,
                    ItemDescription = description,
                    Quantity = 1,
                    UnitPrice = appt.ConsultationFee,
                    Amount = appt.ConsultationFee,
                    ServiceDate = appt.AppointmentDate,
                    Status = appt.Status
                });
            }

            // 2. Eligible unbilled Lab Order Items
            var eligibleLabRows = (await conn.QueryAsync<(
                int LabOrderId,
                string LabOrderCode,
                DateTime OrderDate,
                string OrderStatus,
                decimal OrderTotalAmount,
                int? LabOrderItemId,
                decimal? ItemPrice,
                string? ItemStatus,
                string? TestCode,
                string? TestName,
                int IsItemBilled)>(
                @"SELECT lo.LabOrderId, lo.LabOrderCode, lo.OrderDate, lo.Status AS OrderStatus,
                         lo.TotalAmount AS OrderTotalAmount,
                         loi.LabOrderItemId, loi.Price AS ItemPrice, loi.Status AS ItemStatus,
                         lt.TestCode, lt.TestName,
                         CASE WHEN EXISTS (
                             SELECT 1
                             FROM BillItems bi
                             INNER JOIN Bills b ON bi.BillId = b.BillId
                             WHERE b.Status <> 'Cancelled'
                               AND bi.ItemType = 'LabTest'
                               AND bi.ReferenceId = loi.LabOrderItemId
                         ) THEN 1 ELSE 0 END AS IsItemBilled
                  FROM LabOrders lo
                  LEFT JOIN LabOrderItems loi ON lo.LabOrderId = loi.LabOrderId
                  LEFT JOIN LabTests lt ON loi.LabTestId = lt.LabTestId
                  WHERE lo.PatientId = @PatientId
                    AND lo.IsPaid = 0
                    AND lo.Status <> 'Cancelled'
                  ORDER BY lo.OrderDate ASC, lo.LabOrderId ASC, loi.LabOrderItemId ASC",
                new { PatientId = patientId },
                tx)).ToList();

            foreach (var orderGroup in eligibleLabRows.GroupBy(r => new { r.LabOrderId, r.LabOrderCode, r.OrderDate, r.OrderStatus, r.OrderTotalAmount }))
            {
                var validOrderItems = orderGroup
                    .Where(r => r.LabOrderItemId.HasValue && !string.Equals(r.ItemStatus, "Cancelled", StringComparison.OrdinalIgnoreCase))
                    .ToList();

                foreach (var labItem in validOrderItems.Where(r => r.IsItemBilled == 0))
                {
                    var price = labItem.ItemPrice ?? 0m;
                    var testLabel = !string.IsNullOrWhiteSpace(labItem.TestCode)
                        ? $"{labItem.TestName} ({labItem.TestCode})"
                        : (labItem.TestName ?? "Lab Test");
                    var description = $"{testLabel} - Order {orderGroup.Key.LabOrderCode}";
                    if (description.Length > 200)
                        description = description[..200];

                    items.Add(new EligibleChargeItemDto
                    {
                        SourceType = "LabOrderItem",
                        ItemType = BillItemType.LabTest.ToString(),
                        ReferenceId = labItem.LabOrderItemId!.Value,
                        LabOrderId = orderGroup.Key.LabOrderId,
                        SourceCode = orderGroup.Key.LabOrderCode,
                        ItemDescription = description,
                        Quantity = 1,
                        UnitPrice = price,
                        Amount = price,
                        ServiceDate = orderGroup.Key.OrderDate,
                        Status = orderGroup.Key.OrderStatus
                    });
                }
            }

            // 3. Eligible unbilled Room / Cabin / Admission Stay Segments (already-paid segments excluded)
            var segments = await GetAdmissionSegmentsAsync(
                conn,
                patientId,
                tx,
                chainAllocationId: null,
                activeAsOfDate: activeAdmissionAsOf,
                useExpectedDateIfFuture: useExpectedDateIfFuture);

            foreach (var seg in segments.Where(s => s.UnbilledDays > 0 && s.UnbilledAmount > 0 && !s.IsPaid))
            {
                var desc = BuildAdmissionChargeDescription(
                    seg.RoomType,
                    seg.RoomNumber,
                    seg.BedNumber,
                    seg.UnbilledDays,
                    seg.DailyRate,
                    segmentStatus: seg.Status,
                    isExtraDays: seg.BilledDays > 0);

                var sourceType = string.Equals(seg.RoomType, "Cabin", StringComparison.OrdinalIgnoreCase)
                    ? "Cabin"
                    : "Admission";

                items.Add(new EligibleChargeItemDto
                {
                    SourceType = sourceType,
                    ItemType = BillItemType.RoomCharge.ToString(),
                    ReferenceId = seg.AllocationId,
                    LabOrderId = null,
                    SourceCode = $"SEG-{seg.AllocationId:D4}",
                    ItemDescription = desc,
                    Quantity = seg.UnbilledDays,
                    UnitPrice = seg.DailyRate,
                    Amount = seg.UnbilledAmount,
                    ServiceDate = seg.AdmissionDate,
                    Status = seg.Status
                });
            }

            // 4. Eligible unbilled Pharmacy Line Items (excluding any already-paid or already-billed items)
            var pharmacyLineItems = (await conn.QueryAsync<(
                int OrderItemId,
                int PharmacyOrderId,
                string OrderCode,
                DateTime OrderDate,
                string Status,
                string MedicineName,
                string? Strength,
                int Quantity,
                decimal UnitPrice,
                decimal Subtotal,
                decimal DiscountAmount,
                decimal PaidAmount)>(
                @"SELECT poi.OrderItemId, poi.PharmacyOrderId, po.OrderCode, po.OrderDate, po.Status,
                         m.MedicineName, m.Strength, poi.Quantity, poi.UnitPrice,
                         poi.Subtotal, poi.DiscountAmount, poi.PaidAmount
                  FROM PharmacyOrderItems poi
                  INNER JOIN PharmacyOrders po ON poi.PharmacyOrderId = po.PharmacyOrderId
                  INNER JOIN Medicines m ON poi.MedicineId = m.MedicineId
                  WHERE po.PatientId = @PatientId
                    AND po.Status <> 'Cancelled'
                    AND ISNULL(po.IsPaid, 0) = 0
                    AND ISNULL(poi.IsPaid, 0) = 0
                    AND (poi.Subtotal - poi.DiscountAmount - poi.PaidAmount) > 0
                    AND NOT EXISTS (
                        SELECT 1
                        FROM BillItems bi
                        INNER JOIN Bills b ON bi.BillId = b.BillId
                        WHERE b.Status <> 'Cancelled'
                          AND (
                              (poi.BillItemId IS NOT NULL AND bi.BillItemId = poi.BillItemId)
                              OR (poi.BillItemId IS NULL AND bi.ItemType = 'Medicine' AND bi.ReferenceId = po.PharmacyOrderId
                                  AND NOT EXISTS (SELECT 1 FROM PharmacyOrderItems p2 WHERE p2.BillItemId = bi.BillItemId))
                          )
                    )
                  ORDER BY po.OrderDate ASC, poi.OrderItemId ASC",
                new { PatientId = patientId },
                tx)).ToList();

            foreach (var pli in pharmacyLineItems)
            {
                var netAmount = Math.Max(0m, pli.Subtotal - pli.DiscountAmount - pli.PaidAmount);
                if (netAmount <= 0m) continue;

                var medLabel = !string.IsNullOrWhiteSpace(pli.Strength)
                    ? $"{pli.MedicineName} ({pli.Strength})"
                    : pli.MedicineName;

                int billQty;
                decimal billUnitPrice;
                string desc;

                if (pli.DiscountAmount == 0m && pli.PaidAmount == 0m && pli.Quantity > 0 && pli.Quantity * pli.UnitPrice == netAmount)
                {
                    billQty = pli.Quantity;
                    billUnitPrice = pli.UnitPrice;
                    desc = $"{medLabel} - Rx/Pharmacy ({pli.OrderCode})";
                }
                else if (pli.Quantity > 0 && (netAmount % pli.Quantity == 0m))
                {
                    billQty = pli.Quantity;
                    billUnitPrice = netAmount / pli.Quantity;
                    desc = $"{medLabel} - Rx/Pharmacy ({pli.OrderCode}) [Net]";
                }
                else
                {
                    billQty = 1;
                    billUnitPrice = netAmount;
                    desc = $"{medLabel} x{pli.Quantity} - Rx/Pharmacy ({pli.OrderCode}) [Net Due]";
                }

                if (desc.Length > 200)
                    desc = desc[..200];

                items.Add(new EligibleChargeItemDto
                {
                    SourceType = "Pharmacy",
                    ItemType = BillItemType.Medicine.ToString(),
                    ReferenceId = pli.OrderItemId,
                    LabOrderId = null,
                    SourceCode = pli.OrderCode,
                    ItemDescription = desc,
                    Quantity = billQty,
                    UnitPrice = billUnitPrice,
                    Amount = netAmount,
                    ServiceDate = pli.OrderDate,
                    Status = pli.Status
                });
            }

            return items;
        }

        public async Task<PatientOutstandingDuesResult> GetPatientOutstandingDuesAsync(
            SqlConnection conn,
            int patientId,
            SqlTransaction? tx = null,
            DateTime? activeAdmissionAsOf = null,
            bool useExpectedDateIfFuture = false)
        {
            var unpaidBills = (await conn.QueryAsync<(string BillCode, decimal DueAmount)>(
                @"SELECT BillCode, DueAmount
                  FROM Bills
                  WHERE PatientId = @PatientId
                    AND Status IN ('Unpaid', 'PartiallyPaid')
                    AND DueAmount > 0
                  ORDER BY BillDate ASC",
                new { PatientId = patientId },
                tx)).ToList();

            var unbilledItems = await GetEligibleChargesListAsync(
                conn,
                patientId,
                tx,
                activeAdmissionAsOf: activeAdmissionAsOf,
                useExpectedDateIfFuture: useExpectedDateIfFuture);

            return new PatientOutstandingDuesResult
            {
                UnpaidBillDue = unpaidBills.Sum(b => b.DueAmount),
                UnbilledChargesDue = unbilledItems.Sum(i => i.Amount),
                UnpaidBillCodes = unpaidBills.Select(b => b.BillCode).ToList(),
                UnbilledChargeDescriptions = unbilledItems.Select(i => $"{i.ItemDescription} (৳{i.Amount:0.##})").ToList()
            };
        }

        public async Task<UnifiedPatientBillingResponseDto?> GetUnifiedPatientBillingAsync(SqlConnection conn, int patientId)
        {
            var patient = await conn.QueryFirstOrDefaultAsync<(
                int PatientId,
                string PatientCode,
                string PatientName,
                string PhoneNumber)>(
                @"SELECT PatientId, PatientCode, FirstName + ' ' + LastName AS PatientName, PhoneNumber
                  FROM Patients
                  WHERE PatientId = @PatientId AND IsDeleted = 0",
                new { PatientId = patientId });

            if (patient.PatientId == 0)
                return null;

            var activeAdmission = await conn.QueryFirstOrDefaultAsync<(
                int AllocationId,
                string BedNumber,
                string RoomNumber,
                string RoomType,
                DateTime AdmissionDate)>(
                @"SELECT TOP 1 ba.AllocationId, b.BedNumber, r.RoomNumber, r.RoomType, ba.AdmissionDate
                  FROM BedAllocations ba
                  INNER JOIN Beds b ON ba.BedId = b.BedId
                  INNER JOIN Rooms r ON b.RoomId = r.RoomId
                  WHERE ba.PatientId = @PatientId AND ba.Status = 'Active'
                  ORDER BY ba.AdmissionDate DESC",
                new { PatientId = patientId });

            var bills = (await conn.QueryAsync<UnifiedPatientBillSummaryDto>(
                @"SELECT BillId, BillCode, BillDate, BillType, SubTotal, DiscountAmount,
                         VatAmount, TotalAmount, PaidAmount, DueAmount, Status
                  FROM Bills
                  WHERE PatientId = @PatientId AND Status <> 'Cancelled'
                  ORDER BY BillDate DESC, BillId DESC",
                new { PatientId = patientId })).ToList();

            var billedItems = (await conn.QueryAsync<UnifiedPatientLineItemDto>(
                @"SELECT bi.BillItemId, bi.BillId, b.BillCode, b.Status AS BillStatus,
                         CAST(1 AS BIT) AS IsBilled,
                         bi.ItemType AS SourceType, bi.ItemType, bi.ReferenceId,
                         bi.ItemDescription, bi.Quantity, bi.UnitPrice, bi.Amount,
                         b.BillDate AS ServiceDate
                  FROM BillItems bi
                  INNER JOIN Bills b ON bi.BillId = b.BillId
                  WHERE b.PatientId = @PatientId AND b.Status <> 'Cancelled'
                  ORDER BY b.BillDate DESC, bi.BillItemId ASC",
                new { PatientId = patientId })).ToList();

            var payments = (await conn.QueryAsync<UnifiedPatientPaymentDto>(
                @"SELECT py.PaymentId, py.BillId, b.BillCode, py.PaymentCode, py.PaymentDate,
                         py.Amount, py.PaymentMethod, py.TransactionReference, py.Status
                  FROM Payments py
                  INNER JOIN Bills b ON py.BillId = b.BillId
                  WHERE b.PatientId = @PatientId AND b.Status <> 'Cancelled'
                  ORDER BY py.PaymentDate DESC, py.PaymentId DESC",
                new { PatientId = patientId })).ToList();

            var segments = await GetAdmissionSegmentsAsync(conn, patientId);
            var unbilledItems = await GetEligibleChargesListAsync(conn, patientId);

            // Counter-settled pharmacy items (paid directly at pharmacy without creating a standalone Bill)
            var counterSettledPharmacy = (await conn.QueryAsync<(
                int OrderItemId,
                string OrderCode,
                DateTime OrderDate,
                string MedicineName,
                string? Strength,
                int Quantity,
                decimal PaidAmount,
                bool IsPaid)>(
                @"SELECT poi.OrderItemId, po.OrderCode, po.OrderDate,
                         m.MedicineName, m.Strength, poi.Quantity, poi.PaidAmount, poi.IsPaid
                  FROM PharmacyOrderItems poi
                  INNER JOIN PharmacyOrders po ON poi.PharmacyOrderId = po.PharmacyOrderId
                  INNER JOIN Medicines m ON poi.MedicineId = m.MedicineId
                  WHERE po.PatientId = @PatientId
                    AND po.Status <> 'Cancelled'
                    AND poi.PaidAmount > 0
                    AND NOT EXISTS (
                        SELECT 1
                        FROM BillItems bi
                        INNER JOIN Bills b ON bi.BillId = b.BillId
                        WHERE b.Status <> 'Cancelled'
                          AND (
                              (poi.BillItemId IS NOT NULL AND bi.BillItemId = poi.BillItemId)
                              OR (poi.BillItemId IS NULL AND bi.ItemType = 'Medicine' AND bi.ReferenceId = po.PharmacyOrderId
                                  AND NOT EXISTS (SELECT 1 FROM PharmacyOrderItems p2 WHERE p2.BillItemId = bi.BillItemId))
                          )
                    )
                  ORDER BY po.OrderDate DESC, poi.OrderItemId ASC",
                new { PatientId = patientId })).ToList();

            var allLineItems = new List<UnifiedPatientLineItemDto>(billedItems);
            foreach (var cp in counterSettledPharmacy)
            {
                var medLabel = !string.IsNullOrWhiteSpace(cp.Strength)
                    ? $"{cp.MedicineName} ({cp.Strength})"
                    : cp.MedicineName;
                var desc = $"{medLabel} - Rx/Pharmacy ({cp.OrderCode})";
                if (desc.Length > 200) desc = desc[..200];

                allLineItems.Add(new UnifiedPatientLineItemDto
                {
                    BillItemId = null,
                    BillId = null,
                    BillCode = "PHARMACY-PAID",
                    BillStatus = cp.IsPaid ? "Paid" : "PartiallyPaid",
                    IsBilled = true,
                    SourceType = "Pharmacy",
                    ItemType = BillItemType.Medicine.ToString(),
                    ReferenceId = cp.OrderItemId,
                    ItemDescription = desc,
                    Quantity = cp.Quantity,
                    UnitPrice = cp.Quantity > 0 ? Math.Round(cp.PaidAmount / cp.Quantity, 2) : cp.PaidAmount,
                    Amount = cp.PaidAmount,
                    ServiceDate = cp.OrderDate
                });
            }

            foreach (var u in unbilledItems)
            {
                allLineItems.Add(new UnifiedPatientLineItemDto
                {
                    BillItemId = null,
                    BillId = null,
                    BillCode = "UNBILLED",
                    BillStatus = "Pending Bill",
                    IsBilled = false,
                    SourceType = u.SourceType,
                    ItemType = u.ItemType,
                    ReferenceId = u.ReferenceId,
                    ItemDescription = u.ItemDescription,
                    Quantity = u.Quantity,
                    UnitPrice = u.UnitPrice,
                    Amount = u.Amount,
                    ServiceDate = u.ServiceDate
                });
            }

            var categoryMap = allLineItems
                .GroupBy(i => i.ItemType)
                .Select(g => new UnifiedPatientCategoryTotalDto
                {
                    Category = g.Key,
                    ItemCount = g.Count(),
                    BilledAmount = g.Where(x => x.IsBilled).Sum(x => x.Amount),
                    UnbilledAmount = g.Where(x => !x.IsBilled).Sum(x => x.Amount),
                    TotalAmount = g.Sum(x => x.Amount)
                })
                .OrderByDescending(c => c.TotalAmount)
                .ToList();

            var billedSubTotal = bills.Sum(b => b.SubTotal);
            var totalDiscount = bills.Sum(b => b.DiscountAmount);
            var totalVat = bills.Sum(b => b.VatAmount);
            var totalBilled = bills.Sum(b => b.TotalAmount);
            var counterPaidPharmacyTotal = counterSettledPharmacy.Sum(x => x.PaidAmount);
            var totalPaid = bills.Sum(b => b.PaidAmount) + counterPaidPharmacyTotal;
            var billedDue = bills.Sum(b => b.DueAmount);
            var unbilledSubTotal = unbilledItems.Sum(i => i.Amount);

            return new UnifiedPatientBillingResponseDto
            {
                PatientId = patient.PatientId,
                PatientCode = patient.PatientCode,
                PatientName = patient.PatientName,
                PhoneNumber = patient.PhoneNumber,
                IsCurrentlyAdmitted = activeAdmission.AllocationId > 0,
                ActiveBedInfo = activeAdmission.AllocationId > 0
                    ? $"Bed {activeAdmission.BedNumber} · Room {activeAdmission.RoomNumber} ({activeAdmission.RoomType})"
                    : null,
                BilledSubTotal = billedSubTotal + counterPaidPharmacyTotal,
                TotalDiscount = totalDiscount,
                TotalVat = totalVat,
                TotalBilled = totalBilled + counterPaidPharmacyTotal,
                TotalPaid = totalPaid,
                BilledDue = billedDue,
                UnbilledSubTotal = unbilledSubTotal,
                CombinedTotal = totalBilled + counterPaidPharmacyTotal + unbilledSubTotal,
                RemainingBalance = billedDue + unbilledSubTotal,
                Bills = bills,
                LineItems = allLineItems,
                UnbilledItems = unbilledItems,
                Payments = payments,
                CategoryBreakdown = categoryMap,
                AdmissionSegments = segments
            };
        }
    }
}
