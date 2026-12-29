using System.Data;
using System.Security.Claims;
using Dapper;
using HMS.Data;
using HMS.Data.Entities;
using HMS.Interface;
using HMS.Services;
using HMS.ViewModels.Billing;
using Hospital_Management_API.Models.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace HMS.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class BillingController : ControllerBase
    {
        private readonly IBillingRepository _billingRepo;
        private readonly IAuditLogRepository _auditLogRepo;
        private readonly HospitalBillingHelper _billingHelper;
        private readonly string _connectionString;

        public BillingController(
            IBillingRepository billingRepo,
            IAuditLogRepository auditLogRepo,
            HospitalBillingHelper billingHelper,
            IConfiguration configuration)
        {
            _billingRepo = billingRepo;
            _auditLogRepo = auditLogRepo;
            _billingHelper = billingHelper;
            _connectionString = configuration.GetConnectionString("con")!;
        }

        // ═════════════════════════════════════════════════════════════════
        //  DASHBOARD & REPORTS
        // ═════════════════════════════════════════════════════════════════

        // ── GET /api/billing/dashboard ──────────────────────────────────
        [HttpGet("dashboard")]
        [Authorize(Roles = "Admin,Accountant")]
        public async Task<IActionResult> GetDashboard()
        {
            using var connection = new SqlConnection(_connectionString);
            var dashboard = await connection.QueryFirstOrDefaultAsync(
                "sp_GetBillingDashboard",
                commandType: CommandType.StoredProcedure);
            return Ok(dashboard);
        }

        // ── GET /api/billing/revenue/daily?from=xxx&to=xxx ──────────────
        [HttpGet("revenue/daily")]
        [Authorize(Roles = "Admin,Accountant")]
        public async Task<IActionResult> GetDailyRevenue([FromQuery] DateTime from, [FromQuery] DateTime to)
        {
            var revenue = await _billingRepo.GetDailyRevenueAsync(from, to);
            return Ok(revenue);
        }

        // ── GET /api/billing/revenue/monthly?year=2026 ──────────────────
        [HttpGet("revenue/monthly")]
        [Authorize(Roles = "Admin,Accountant")]
        public async Task<IActionResult> GetMonthlyRevenue([FromQuery] int? year)
        {
            var targetYear = year ?? DateTime.Now.Year;
            var revenue = await _billingRepo.GetMonthlyRevenueAsync(targetYear);
            return Ok(revenue);
        }

        // ── GET /api/billing/summary/payment-methods?from=xxx&to=xxx ────
        [HttpGet("summary/payment-methods")]
        [Authorize(Roles = "Admin,Accountant")]
        public async Task<IActionResult> GetPaymentMethodSummary([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        {
            var fromDate = from ?? new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1);
            var toDate = to ?? DateTime.Now;
            var summary = await _billingRepo.GetPaymentMethodSummaryAsync(fromDate, toDate);
            return Ok(summary);
        }

        // ── GET /api/billing/summary/bill-types?from=xxx&to=xxx ─────────
        [HttpGet("summary/bill-types")]
        [Authorize(Roles = "Admin,Accountant")]
        public async Task<IActionResult> GetBillTypeSummary([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        {
            var fromDate = from ?? new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1);
            var toDate = to ?? DateTime.Now;
            var summary = await _billingRepo.GetBillTypeSummaryAsync(fromDate, toDate);
            return Ok(summary);
        }

        // ── GET /api/billing/summary/patient/{patientId} ────────────────
        [HttpGet("summary/patient/{patientId}")]
        [Authorize(Roles = "Admin,Accountant,Receptionist")]
        public async Task<IActionResult> GetPatientBillingSummary(int patientId)
        {
            var summary = await _billingRepo.GetPatientBillingSummaryAsync(patientId);
            if (summary == null)
                return NotFound(new { Message = "Patient not found." });
            return Ok(summary);
        }

        // ═════════════════════════════════════════════════════════════════
        //  BILLS
        // ═════════════════════════════════════════════════════════════════

        // ── GET /api/billing/bills ──────────────────────────────────────
        [HttpGet("bills")]
        [Authorize(Roles = "Admin,Accountant,Receptionist,Doctor")]
        public async Task<IActionResult> GetAllBills()
        {
            using var connection = new SqlConnection(_connectionString);
            var bills = await connection.QueryAsync(
                @"SELECT b.BillId, b.BillCode, b.PatientId,
                         p.PatientCode, p.FirstName + ' ' + p.LastName AS PatientName, p.PhoneNumber AS PatientPhone,
                         b.BillDate, b.BillType, b.SubTotal, b.DiscountAmount, b.DiscountReason,
                         b.VatAmount, b.TotalAmount, b.PaidAmount, b.DueAmount, b.Status,
                         b.CreatedByUserId, u.UserName AS CreatedByUser, b.CreatedAt
                  FROM Bills b
                  INNER JOIN Patients p ON b.PatientId = p.PatientId
                  LEFT JOIN Users u ON b.CreatedByUserId = u.Id
                  ORDER BY b.BillDate DESC, b.BillId DESC");
            return Ok(bills);
        }

        // ── GET /api/billing/bills/{id} ─────────────────────────────────
        [HttpGet("bills/{id}")]
        [Authorize(Roles = "Admin,Accountant,Receptionist,Doctor,Patient,User")]
        public async Task<IActionResult> GetBillById(int id)
        {
            using var connection = new SqlConnection(_connectionString);
            using var multi = await connection.QueryMultipleAsync(
                "sp_GetBillDetails",
                new { BillId = id },
                commandType: CommandType.StoredProcedure);

            var bill = await multi.ReadFirstOrDefaultAsync();
            if (bill == null)
                return NotFound(new { Message = "Bill not found." });

            var items = await multi.ReadAsync();
            var payments = await multi.ReadAsync();

            return Ok(new { Bill = bill, Items = items, Payments = payments });
        }

        // ── GET /api/billing/bills/details/{id} ─────────────────────────
        [HttpGet("bills/details/{id}")]
        [Authorize(Roles = "Admin,Accountant,Receptionist")]
        public async Task<IActionResult> GetBillDetails(int id)
        {
            var details = await _billingRepo.GetBillDetailsAsync(id);
            if (details == null)
                return NotFound(new { Message = "Bill not found." });
            return Ok(details);
        }

        // ── GET /api/billing/bills/patient/{patientId} ──────────────────
        [HttpGet("bills/patient/{patientId}")]
        [Authorize(Roles = "Admin,Accountant,Receptionist,Doctor,Patient,User")]
        public async Task<IActionResult> GetBillsByPatient(int patientId)
        {
            var bills = await _billingRepo.GetByPatientAsync(patientId);
            return Ok(bills);
        }

        // ── GET /api/billing/bills/unpaid ───────────────────────────────
        [HttpGet("bills/unpaid")]
        [Authorize(Roles = "Admin,Accountant,Receptionist")]
        public async Task<IActionResult> GetUnpaidBills()
        {
            using var connection = new SqlConnection(_connectionString);
            var bills = await connection.QueryAsync(
                "sp_GetUnpaidBills",
                commandType: CommandType.StoredProcedure);
            return Ok(bills);
        }

        // ── GET /api/billing/bills/status/{status} ──────────────────────
        [HttpGet("bills/status/{status}")]
        [Authorize(Roles = "Admin,Accountant,Receptionist")]
        public async Task<IActionResult> GetBillsByStatus(string status)
        {
            using var connection = new SqlConnection(_connectionString);
            var bills = await connection.QueryAsync(
                @"SELECT b.BillId, b.BillCode, b.PatientId,
                         p.PatientCode, p.FirstName + ' ' + p.LastName AS PatientName, p.PhoneNumber AS PatientPhone,
                         b.BillDate, b.BillType, b.SubTotal, b.DiscountAmount, b.DiscountReason,
                         b.VatAmount, b.TotalAmount, b.PaidAmount, b.DueAmount, b.Status,
                         b.CreatedByUserId, u.UserName AS CreatedByUser, b.CreatedAt
                  FROM Bills b
                  INNER JOIN Patients p ON b.PatientId = p.PatientId
                  LEFT JOIN Users u ON b.CreatedByUserId = u.Id
                  WHERE b.Status = @Status
                  ORDER BY b.BillDate DESC, b.BillId DESC",
                new { Status = status });
            return Ok(bills);
        }

        // ── GET /api/billing/bills/daterange?from=xxx&to=xxx ────────────
        [HttpGet("bills/daterange")]
        [Authorize(Roles = "Admin,Accountant,Receptionist")]
        public async Task<IActionResult> GetBillsByDateRange([FromQuery] DateTime from, [FromQuery] DateTime to)
        {
            using var connection = new SqlConnection(_connectionString);
            var bills = await connection.QueryAsync(
                @"SELECT b.BillId, b.BillCode, b.PatientId,
                         p.PatientCode, p.FirstName + ' ' + p.LastName AS PatientName, p.PhoneNumber AS PatientPhone,
                         b.BillDate, b.BillType, b.SubTotal, b.DiscountAmount, b.DiscountReason,
                         b.VatAmount, b.TotalAmount, b.PaidAmount, b.DueAmount, b.Status,
                         b.CreatedByUserId, u.UserName AS CreatedByUser, b.CreatedAt
                  FROM Bills b
                  INNER JOIN Patients p ON b.PatientId = p.PatientId
                  LEFT JOIN Users u ON b.CreatedByUserId = u.Id
                  WHERE CAST(b.BillDate AS DATE) >= CAST(@From AS DATE)
                    AND CAST(b.BillDate AS DATE) <= CAST(@To AS DATE)
                  ORDER BY b.BillDate DESC, b.BillId DESC",
                new { From = from, To = to });
            return Ok(bills);
        }

        // ── GET /api/billing/patients/{patientId}/unified ───────────────
        [HttpGet("patients/{patientId}/unified")]
        [Authorize(Roles = "Admin,Accountant,Receptionist,Doctor")]
        public async Task<IActionResult> GetUnifiedPatientBilling(int patientId)
        {
            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();
            var unified = await _billingHelper.GetUnifiedPatientBillingAsync(connection, patientId);
            if (unified == null)
                return NotFound(new { Message = "Patient not found." });
            return Ok(unified);
        }

        // ── GET /api/billing/patients/{patientId}/eligible-charges ──────
        [HttpGet("patients/{patientId}/eligible-charges")]
        [Authorize(Roles = "Admin,Accountant,Receptionist,Doctor")]
        public async Task<IActionResult> GetEligibleCharges(int patientId)
        {
            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            var patient = await connection.QueryFirstOrDefaultAsync<(int PatientId, string PatientCode, string PatientName)>(
                @"SELECT PatientId, PatientCode, FirstName + ' ' + LastName AS PatientName
                  FROM Patients
                  WHERE PatientId = @PatientId AND IsDeleted = 0",
                new { PatientId = patientId });

            if (patient.PatientId == 0)
                return NotFound(new { Message = "Patient not found." });

            var items = await _billingHelper.GetEligibleChargesListAsync(connection, patientId);

            // Existing unpaid/partially-paid invoices for informational notice
            var unpaidBills = (await connection.QueryAsync<(string BillCode, decimal DueAmount)>(
                @"SELECT BillCode, DueAmount
                  FROM Bills
                  WHERE PatientId = @PatientId
                    AND Status IN ('Unpaid', 'PartiallyPaid')
                    AND DueAmount > 0
                  ORDER BY BillDate DESC",
                new { PatientId = patientId })).ToList();

            var apptItems = items.Where(i => i.ItemType == BillItemType.Consultation.ToString()).ToList();
            var labItems = items.Where(i => i.ItemType == BillItemType.LabTest.ToString()).ToList();
            var admItems = items.Where(i => i.ItemType == BillItemType.RoomCharge.ToString()).ToList();
            var phmItems = items.Where(i => i.ItemType == BillItemType.Medicine.ToString()).ToList();

            bool hasAppt = apptItems.Any();
            bool hasLab = labItems.Any();
            bool hasAdm = admItems.Any();
            bool hasPhm = phmItems.Any();

            int activeSourceTypes = (hasAppt ? 1 : 0) + (hasLab ? 1 : 0) + (hasAdm ? 1 : 0) + (hasPhm ? 1 : 0);
            string recommendedBillType = activeSourceTypes > 1
                ? BillType.Combined.ToString()
                : hasLab
                    ? BillType.LabTest.ToString()
                    : hasAdm
                        ? BillType.Admission.ToString()
                        : hasPhm
                            ? BillType.Pharmacy.ToString()
                            : BillType.Appointment.ToString();

            var response = new PatientEligibleChargesResponseDto
            {
                PatientId = patient.PatientId,
                PatientCode = patient.PatientCode,
                PatientName = patient.PatientName,
                HasAppointmentCharges = hasAppt,
                HasLabCharges = hasLab,
                HasAdmissionCharges = hasAdm,
                HasPharmacyCharges = hasPhm,
                AppointmentChargeCount = apptItems.Count,
                LabChargeCount = labItems.Count,
                AdmissionChargeCount = admItems.Count,
                PharmacyChargeCount = phmItems.Count,
                AppointmentSubTotal = apptItems.Sum(i => i.Amount),
                LabSubTotal = labItems.Sum(i => i.Amount),
                AdmissionSubTotal = admItems.Sum(i => i.Amount),
                PharmacySubTotal = phmItems.Sum(i => i.Amount),
                SubTotal = items.Sum(i => i.Amount),
                RecommendedBillType = recommendedBillType,
                UnpaidInvoiceCount = unpaidBills.Count,
                UnpaidInvoiceDueAmount = unpaidBills.Sum(b => b.DueAmount),
                UnpaidBillCodes = unpaidBills.Select(b => b.BillCode).ToList(),
                Items = items
            };

            return Ok(response);
        }

        // ── POST /api/billing/bills ─────────────────────────────────────
        [HttpPost("bills")]
        [Authorize(Roles = "Admin,Accountant,Receptionist")]
        public async Task<IActionResult> CreateBill([FromBody] CreateBillDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            if (dto.PatientId <= 0)
                return BadRequest(new { Message = "A valid patient is required." });

            if (dto.Items == null || !dto.Items.Any())
                return BadRequest(new { Message = "At least one bill item is required." });

            if (dto.DiscountAmount < 0 || dto.VatAmount < 0)
                return BadRequest(new { Message = "Discount and VAT amounts cannot be negative." });

            foreach (var item in dto.Items)
            {
                if (string.IsNullOrWhiteSpace(item.ItemDescription))
                    return BadRequest(new { Message = "Each bill item must have a description." });
                if (item.Quantity <= 0)
                    return BadRequest(new { Message = $"Invalid quantity for item '{item.ItemDescription}'." });
                if (item.UnitPrice < 0)
                    return BadRequest(new { Message = $"Unit price cannot be negative for item '{item.ItemDescription}'." });
            }

            // Prevent duplicate source charges inside the same request payload
            var duplicateRefs = dto.Items
                .Where(i => i.ReferenceId.HasValue)
                .GroupBy(i => new { i.ItemType, ReferenceId = i.ReferenceId!.Value })
                .FirstOrDefault(g => g.Count() > 1);

            if (duplicateRefs != null)
            {
                return BadRequest(new
                {
                    Message = $"Duplicate {duplicateRefs.Key.ItemType} charge (ID #{duplicateRefs.Key.ReferenceId}) in bill items.",
                    Code = "DUPLICATE_SOURCE_ITEM"
                });
            }

            var currentUserId = GetCurrentUserId();
            if (!currentUserId.HasValue)
                return Unauthorized(new { Message = "User authentication required." });

            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();
            using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable);

            try
            {
                // 1. Verify patient exists
                var patientExists = await connection.ExecuteScalarAsync<int>(
                    @"SELECT COUNT(1) FROM Patients WITH (ROWLOCK) WHERE PatientId = @PatientId AND IsDeleted = 0",
                    new { dto.PatientId },
                    transaction);

                if (patientExists == 0)
                {
                    await transaction.RollbackAsync();
                    return NotFound(new { Message = "Selected patient was not found." });
                }

                // 2. Verify BillCode uniqueness
                var codeExists = await connection.ExecuteScalarAsync<int>(
                    @"SELECT COUNT(1) FROM Bills WITH (UPDLOCK, HOLDLOCK) WHERE BillCode = @BillCode",
                    new { dto.BillCode },
                    transaction);

                if (codeExists > 0)
                {
                    await transaction.RollbackAsync();
                    return Conflict(new { Message = $"Bill code '{dto.BillCode}' already exists. Please try again." });
                }

                // 3. Validate each source-linked item against authoritative database state under lock
                var normalizedItems = new List<BillItem>();

                foreach (var item in dto.Items)
                {
                    var desc = item.ItemDescription.Trim();
                    if (desc.Length > 200)
                        desc = desc.Substring(0, 200);

                    if (item.ReferenceId.HasValue && item.ItemType == BillItemType.Consultation)
                    {
                        var appt = await connection.QueryFirstOrDefaultAsync<(
                            int AppointmentId,
                            string AppointmentCode,
                            int PatientId,
                            string Status,
                            decimal ConsultationFee,
                            bool IsPaid)>(
                            @"SELECT AppointmentId, AppointmentCode, PatientId, Status, ConsultationFee, IsPaid
                              FROM Appointments WITH (UPDLOCK, HOLDLOCK)
                              WHERE AppointmentId = @AppointmentId",
                            new { AppointmentId = item.ReferenceId.Value },
                            transaction);

                        if (appt.AppointmentId == 0)
                        {
                            await transaction.RollbackAsync();
                            return BadRequest(new
                            {
                                Message = $"Referenced appointment (#{item.ReferenceId.Value}) was not found.",
                                Code = "CHARGE_UNAVAILABLE"
                            });
                        }

                        if (appt.PatientId != dto.PatientId)
                        {
                            await transaction.RollbackAsync();
                            return BadRequest(new
                            {
                                Message = $"Appointment {appt.AppointmentCode} does not belong to the selected patient.",
                                Code = "PATIENT_MISMATCH"
                            });
                        }

                        if (appt.IsPaid)
                        {
                            await transaction.RollbackAsync();
                            return Conflict(new
                            {
                                Message = $"Appointment {appt.AppointmentCode} has already been paid and cannot be billed again.",
                                Code = "CHARGE_UNAVAILABLE"
                            });
                        }

                        if (string.Equals(appt.Status, "Cancelled", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(appt.Status, "NoShow", StringComparison.OrdinalIgnoreCase))
                        {
                            await transaction.RollbackAsync();
                            return Conflict(new
                            {
                                Message = $"Appointment {appt.AppointmentCode} is marked as {appt.Status} and is not eligible for billing.",
                                Code = "CHARGE_UNAVAILABLE"
                            });
                        }

                        var existingBillCode = await connection.QueryFirstOrDefaultAsync<string>(
                            @"SELECT TOP 1 b.BillCode
                              FROM BillItems bi WITH (UPDLOCK, HOLDLOCK)
                              INNER JOIN Bills b WITH (UPDLOCK, HOLDLOCK) ON bi.BillId = b.BillId
                              WHERE b.Status <> 'Cancelled'
                                AND bi.ItemType = 'Consultation'
                                AND bi.ReferenceId = @ReferenceId",
                            new { ReferenceId = appt.AppointmentId },
                            transaction);

                        if (!string.IsNullOrEmpty(existingBillCode))
                        {
                            await transaction.RollbackAsync();
                            return Conflict(new
                            {
                                Message = $"Appointment {appt.AppointmentCode} is already included in active bill {existingBillCode}.",
                                Code = "CHARGE_UNAVAILABLE"
                            });
                        }

                        if (item.Quantity != 1 || item.UnitPrice != appt.ConsultationFee)
                        {
                            await transaction.RollbackAsync();
                            return BadRequest(new
                            {
                                Message = $"Price or quantity for appointment {appt.AppointmentCode} does not match the recorded consultation fee (৳{appt.ConsultationFee:0.00}).",
                                Code = "PRICE_MISMATCH"
                            });
                        }

                        normalizedItems.Add(new BillItem
                        {
                            ItemDescription = desc,
                            ItemType = BillItemType.Consultation,
                            ReferenceId = appt.AppointmentId,
                            Quantity = 1,
                            UnitPrice = appt.ConsultationFee,
                            Amount = appt.ConsultationFee
                        });
                    }
                    else if (item.ReferenceId.HasValue && item.ItemType == BillItemType.LabTest)
                    {
                        var labRow = await connection.QueryFirstOrDefaultAsync<(
                            int LabOrderItemId,
                            int LabOrderId,
                            string LabOrderCode,
                            int PatientId,
                            string OrderStatus,
                            bool IsPaid,
                            decimal ItemPrice,
                            string ItemStatus,
                            string TestCode,
                            string TestName)>(
                            @"SELECT loi.LabOrderItemId, lo.LabOrderId, lo.LabOrderCode, lo.PatientId,
                                     lo.Status AS OrderStatus, lo.IsPaid,
                                     loi.Price AS ItemPrice, loi.Status AS ItemStatus,
                                     lt.TestCode, lt.TestName
                              FROM LabOrderItems loi WITH (UPDLOCK, HOLDLOCK)
                              INNER JOIN LabOrders lo WITH (UPDLOCK, HOLDLOCK) ON loi.LabOrderId = lo.LabOrderId
                              INNER JOIN LabTests lt ON loi.LabTestId = lt.LabTestId
                              WHERE loi.LabOrderItemId = @LabOrderItemId",
                            new { LabOrderItemId = item.ReferenceId.Value },
                            transaction);

                        if (labRow.LabOrderItemId == 0)
                        {
                            await transaction.RollbackAsync();
                            return BadRequest(new
                            {
                                Message = $"Referenced lab test item (#{item.ReferenceId.Value}) was not found.",
                                Code = "CHARGE_UNAVAILABLE"
                            });
                        }

                        if (labRow.PatientId != dto.PatientId)
                        {
                            await transaction.RollbackAsync();
                            return BadRequest(new
                            {
                                Message = $"Lab test {labRow.TestName} ({labRow.LabOrderCode}) does not belong to the selected patient.",
                                Code = "PATIENT_MISMATCH"
                            });
                        }

                        if (labRow.IsPaid)
                        {
                            await transaction.RollbackAsync();
                            return Conflict(new
                            {
                                Message = $"Lab order {labRow.LabOrderCode} ({labRow.TestName}) has already been paid and cannot be billed again.",
                                Code = "CHARGE_UNAVAILABLE"
                            });
                        }

                        if (string.Equals(labRow.OrderStatus, "Cancelled", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(labRow.ItemStatus, "Cancelled", StringComparison.OrdinalIgnoreCase))
                        {
                            await transaction.RollbackAsync();
                            return Conflict(new
                            {
                                Message = $"Lab test {labRow.TestName} ({labRow.LabOrderCode}) is cancelled and is not eligible for billing.",
                                Code = "CHARGE_UNAVAILABLE"
                            });
                        }

                        var existingBillCode = await connection.QueryFirstOrDefaultAsync<string>(
                            @"SELECT TOP 1 b.BillCode
                              FROM BillItems bi WITH (UPDLOCK, HOLDLOCK)
                              INNER JOIN Bills b WITH (UPDLOCK, HOLDLOCK) ON bi.BillId = b.BillId
                              WHERE b.Status <> 'Cancelled'
                                AND bi.ItemType = 'LabTest'
                                AND bi.ReferenceId = @ReferenceId",
                            new { ReferenceId = labRow.LabOrderItemId },
                            transaction);

                        if (!string.IsNullOrEmpty(existingBillCode))
                        {
                            await transaction.RollbackAsync();
                            return Conflict(new
                            {
                                Message = $"Lab test {labRow.TestName} ({labRow.LabOrderCode}) is already included in active bill {existingBillCode}.",
                                Code = "CHARGE_UNAVAILABLE"
                            });
                        }

                        if (item.Quantity != 1 || item.UnitPrice != labRow.ItemPrice)
                        {
                            await transaction.RollbackAsync();
                            return BadRequest(new
                            {
                                Message = $"Price or quantity for lab test {labRow.TestName} ({labRow.LabOrderCode}) does not match the recorded charge (৳{labRow.ItemPrice:0.00}).",
                                Code = "PRICE_MISMATCH"
                            });
                        }

                        normalizedItems.Add(new BillItem
                        {
                            ItemDescription = desc,
                            ItemType = BillItemType.LabTest,
                            ReferenceId = labRow.LabOrderItemId,
                            Quantity = 1,
                            UnitPrice = labRow.ItemPrice,
                            Amount = labRow.ItemPrice
                        });
                    }
                    else if (item.ReferenceId.HasValue && item.ItemType == BillItemType.RoomCharge)
                    {
                        var alloc = await connection.QueryFirstOrDefaultAsync<(
                            int AllocationId,
                            int PatientId,
                            string Status,
                            bool IsPaid,
                            decimal? DailyRate,
                            decimal? BedDailyCharge,
                            decimal? RoomDailyCharge,
                            DateTime AdmissionDate,
                            DateTime? ExpectedDischargeDate,
                            DateTime? ActualDischargeDate)>(
                            @"SELECT ba.AllocationId, ba.PatientId, ba.Status, ba.IsPaid,
                                     ba.DailyRate,
                                     b.DailyChargeAmount AS BedDailyCharge,
                                     r.DailyChargeAmount AS RoomDailyCharge,
                                     ba.AdmissionDate, ba.ExpectedDischargeDate, ba.ActualDischargeDate
                              FROM BedAllocations ba WITH (UPDLOCK, HOLDLOCK)
                              INNER JOIN Beds b ON ba.BedId = b.BedId
                              INNER JOIN Rooms r ON b.RoomId = r.RoomId
                              WHERE ba.AllocationId = @AllocationId",
                            new { AllocationId = item.ReferenceId.Value },
                            transaction);

                        if (alloc.AllocationId == 0)
                        {
                            await transaction.RollbackAsync();
                            return BadRequest(new
                            {
                                Message = $"Referenced admission segment (#{item.ReferenceId.Value}) was not found.",
                                Code = "CHARGE_UNAVAILABLE"
                            });
                        }

                        if (alloc.PatientId != dto.PatientId)
                        {
                            await transaction.RollbackAsync();
                            return BadRequest(new
                            {
                                Message = $"Admission segment #{alloc.AllocationId} does not belong to the selected patient.",
                                Code = "PATIENT_MISMATCH"
                            });
                        }

                        bool isClosed = !string.Equals(alloc.Status, "Active", StringComparison.OrdinalIgnoreCase);
                        if (isClosed && alloc.IsPaid)
                        {
                            await transaction.RollbackAsync();
                            return Conflict(new
                            {
                                Message = $"Stay segment #{alloc.AllocationId} has already been paid and settled.",
                                Code = "CHARGE_UNAVAILABLE"
                            });
                        }

                        var existingAgg = await connection.QueryFirstOrDefaultAsync<(int BilledDays, int PaidDays, string? BillCode)>(
                            @"SELECT ISNULL(SUM(bi.Quantity), 0) AS BilledDays,
                                     ISNULL(SUM(CASE WHEN b.Status = 'Paid' THEN bi.Quantity ELSE 0 END), 0) AS PaidDays,
                                     MAX(b.BillCode) AS BillCode
                              FROM BillItems bi WITH (UPDLOCK, HOLDLOCK)
                              INNER JOIN Bills b WITH (UPDLOCK, HOLDLOCK) ON bi.BillId = b.BillId
                              WHERE b.Status <> 'Cancelled'
                                AND bi.ItemType = 'RoomCharge'
                                AND bi.ReferenceId = @AllocationId",
                            new { alloc.AllocationId },
                            transaction);

                        DateTime effectiveEnd = isClosed
                            ? (alloc.ActualDischargeDate ?? DateTime.Now)
                            : (alloc.ExpectedDischargeDate.HasValue && alloc.ExpectedDischargeDate.Value.Date > DateTime.Today
                                ? alloc.ExpectedDischargeDate.Value
                                : DateTime.Now);
                        int totalDays = HospitalBillingHelper.CalculateStayDays(alloc.AdmissionDate, effectiveEnd);
                        int coveredDays = Math.Max(existingAgg.BilledDays, existingAgg.PaidDays);
                        int remainingUnbilledDays = Math.Max(0, totalDays - coveredDays);

                        if (remainingUnbilledDays <= 0)
                        {
                            await transaction.RollbackAsync();
                            return Conflict(new
                            {
                                Message = $"Stay segment #{alloc.AllocationId} is already billed or settled" +
                                          (!string.IsNullOrEmpty(existingAgg.BillCode) ? $" (Bill {existingAgg.BillCode})." : "."),
                                Code = "CHARGE_UNAVAILABLE"
                            });
                        }

                        if (item.Quantity > remainingUnbilledDays)
                        {
                            await transaction.RollbackAsync();
                            return Conflict(new
                            {
                                Message = $"Requested stay days ({item.Quantity}) exceed remaining unbilled days ({remainingUnbilledDays}) for segment #{alloc.AllocationId}.",
                                Code = "CHARGE_UNAVAILABLE"
                            });
                        }

                        var dailyRate = HospitalBillingHelper.ResolveDailyRate(alloc.DailyRate, alloc.BedDailyCharge, alloc.RoomDailyCharge);
                        if (dailyRate > 0 && item.UnitPrice != dailyRate)
                        {
                            await transaction.RollbackAsync();
                            return BadRequest(new
                            {
                                Message = $"Daily bed rate for admission segment #{alloc.AllocationId} does not match the recorded rate (৳{dailyRate:0.00}).",
                                Code = "PRICE_MISMATCH"
                            });
                        }

                        normalizedItems.Add(new BillItem
                        {
                            ItemDescription = desc,
                            ItemType = BillItemType.RoomCharge,
                            ReferenceId = alloc.AllocationId,
                            Quantity = item.Quantity,
                            UnitPrice = item.UnitPrice,
                            Amount = item.Quantity * item.UnitPrice
                        });
                    }
                    else if (item.ReferenceId.HasValue && item.ItemType == BillItemType.Medicine)
                    {
                        var poi = await connection.QueryFirstOrDefaultAsync<(
                            int OrderItemId,
                            int PharmacyOrderId,
                            string OrderCode,
                            int? PatientId,
                            string MedicineName,
                            int Quantity,
                            decimal UnitPrice,
                            decimal Subtotal,
                            decimal DiscountAmount,
                            decimal PaidAmount,
                            bool ItemIsPaid,
                            bool OrderIsPaid,
                            int? BillItemId,
                            string Status)>(
                            @"SELECT poi.OrderItemId, po.PharmacyOrderId, po.OrderCode, po.PatientId,
                                     m.MedicineName, poi.Quantity, poi.UnitPrice,
                                     poi.Subtotal, poi.DiscountAmount, poi.PaidAmount,
                                     poi.IsPaid AS ItemIsPaid, po.IsPaid AS OrderIsPaid,
                                     poi.BillItemId, po.Status
                              FROM PharmacyOrderItems poi WITH (UPDLOCK, HOLDLOCK)
                              INNER JOIN PharmacyOrders po WITH (UPDLOCK, HOLDLOCK) ON poi.PharmacyOrderId = po.PharmacyOrderId
                              INNER JOIN Medicines m ON poi.MedicineId = m.MedicineId
                              WHERE poi.OrderItemId = @OrderItemId",
                            new { OrderItemId = item.ReferenceId.Value },
                            transaction);

                        if (poi.OrderItemId == 0)
                        {
                            await transaction.RollbackAsync();
                            return BadRequest(new
                            {
                                Message = $"Referenced pharmacy medicine line item (#{item.ReferenceId.Value}) was not found.",
                                Code = "CHARGE_UNAVAILABLE"
                            });
                        }

                        if (poi.PatientId.HasValue && poi.PatientId.Value != dto.PatientId)
                        {
                            await transaction.RollbackAsync();
                            return BadRequest(new
                            {
                                Message = $"Pharmacy item {poi.MedicineName} ({poi.OrderCode}) does not belong to the selected patient.",
                                Code = "PATIENT_MISMATCH"
                            });
                        }

                        if (string.Equals(poi.Status, "Cancelled", StringComparison.OrdinalIgnoreCase))
                        {
                            await transaction.RollbackAsync();
                            return Conflict(new
                            {
                                Message = $"Pharmacy order {poi.OrderCode} is cancelled and cannot be billed.",
                                Code = "CHARGE_UNAVAILABLE"
                            });
                        }

                        if (poi.ItemIsPaid || poi.OrderIsPaid)
                        {
                            await transaction.RollbackAsync();
                            return Conflict(new
                            {
                                Message = $"Medicine item {poi.MedicineName} ({poi.OrderCode}) has already been paid and settled.",
                                Code = "CHARGE_UNAVAILABLE"
                            });
                        }

                        string? existingBillCode = null;
                        if (poi.BillItemId.HasValue)
                        {
                            existingBillCode = await connection.QueryFirstOrDefaultAsync<string>(
                                @"SELECT TOP 1 b.BillCode
                                  FROM BillItems bi WITH (UPDLOCK, HOLDLOCK)
                                  INNER JOIN Bills b WITH (UPDLOCK, HOLDLOCK) ON bi.BillId = b.BillId
                                  WHERE bi.BillItemId = @BillItemId
                                    AND b.Status <> 'Cancelled'",
                                new { BillItemId = poi.BillItemId.Value },
                                transaction);
                        }
                        else
                        {
                            existingBillCode = await connection.QueryFirstOrDefaultAsync<string>(
                                @"SELECT TOP 1 b.BillCode
                                  FROM BillItems bi WITH (UPDLOCK, HOLDLOCK)
                                  INNER JOIN Bills b WITH (UPDLOCK, HOLDLOCK) ON bi.BillId = b.BillId
                                  WHERE b.Status <> 'Cancelled'
                                    AND bi.ItemType = 'Medicine'
                                    AND bi.ReferenceId = @OrderId
                                    AND NOT EXISTS (SELECT 1 FROM PharmacyOrderItems p2 WHERE p2.BillItemId = bi.BillItemId)",
                                new { OrderId = poi.PharmacyOrderId },
                                transaction);
                        }

                        if (!string.IsNullOrEmpty(existingBillCode))
                        {
                            await transaction.RollbackAsync();
                            return Conflict(new
                            {
                                Message = $"Medicine item {poi.MedicineName} ({poi.OrderCode}) is already included in active bill {existingBillCode}.",
                                Code = "CHARGE_UNAVAILABLE"
                            });
                        }

                        var expectedNet = Math.Max(0m, poi.Subtotal - poi.DiscountAmount - poi.PaidAmount);
                        if (expectedNet <= 0m)
                        {
                            await transaction.RollbackAsync();
                            return Conflict(new
                            {
                                Message = $"Medicine item {poi.MedicineName} ({poi.OrderCode}) has zero remaining balance.",
                                Code = "CHARGE_UNAVAILABLE"
                            });
                        }

                        var requestedAmount = item.Quantity * item.UnitPrice;
                        bool exactMatch = requestedAmount == expectedNet &&
                                          (item.Quantity == poi.Quantity || item.Quantity == 1);

                        if (!exactMatch)
                        {
                            await transaction.RollbackAsync();
                            return BadRequest(new
                            {
                                Message = $"Amount for medicine {poi.MedicineName} ({poi.OrderCode}) does not match the remaining due (৳{expectedNet:0.00}).",
                                Code = "PRICE_MISMATCH"
                            });
                        }

                        normalizedItems.Add(new BillItem
                        {
                            ItemDescription = desc,
                            ItemType = BillItemType.Medicine,
                            ReferenceId = poi.OrderItemId,
                            Quantity = item.Quantity,
                            UnitPrice = item.UnitPrice,
                            Amount = expectedNet
                        });
                    }
                    else
                    {
                        normalizedItems.Add(new BillItem
                        {
                            ItemDescription = desc,
                            ItemType = item.ItemType,
                            ReferenceId = item.ReferenceId,
                            Quantity = item.Quantity,
                            UnitPrice = item.UnitPrice,
                            Amount = item.Quantity * item.UnitPrice
                        });
                    }
                }

                decimal subTotal = normalizedItems.Sum(i => i.Amount);
                if (dto.DiscountAmount > subTotal)
                {
                    await transaction.RollbackAsync();
                    return BadRequest(new { Message = $"Discount amount (৳{dto.DiscountAmount:0.00}) cannot exceed subtotal (৳{subTotal:0.00})." });
                }

                decimal totalAmount = subTotal - dto.DiscountAmount + dto.VatAmount;

                var distinctItemTypes = normalizedItems.Select(i => i.ItemType).Distinct().ToList();
                BillType effectiveBillType = dto.BillType;
                if (distinctItemTypes.Count > 1)
                {
                    effectiveBillType = BillType.Combined;
                }
                else if (distinctItemTypes.Count == 1)
                {
                    effectiveBillType = distinctItemTypes[0] switch
                    {
                        BillItemType.Consultation => BillType.Appointment,
                        BillItemType.LabTest => BillType.LabTest,
                        BillItemType.RoomCharge => BillType.Admission,
                        BillItemType.Medicine => BillType.Pharmacy,
                        _ => dto.BillType
                    };
                }

                var now = DateTime.Now;
                var newBillId = await connection.ExecuteScalarAsync<int>(
                    @"INSERT INTO Bills (
                          BillCode, PatientId, BillDate, BillType, SubTotal,
                          DiscountAmount, DiscountReason, VatAmount, TotalAmount,
                          PaidAmount, DueAmount, Status, CreatedByUserId, CreatedAt
                      )
                      VALUES (
                          @BillCode, @PatientId, @BillDate, @BillType, @SubTotal,
                          @DiscountAmount, @DiscountReason, @VatAmount, @TotalAmount,
                          0, @DueAmount, @Status, @CreatedByUserId, @CreatedAt
                      );
                      SELECT CAST(SCOPE_IDENTITY() AS INT);",
                    new
                    {
                        BillCode = dto.BillCode.Trim(),
                        dto.PatientId,
                        BillDate = now,
                        BillType = effectiveBillType.ToString(),
                        SubTotal = subTotal,
                        dto.DiscountAmount,
                        DiscountReason = string.IsNullOrWhiteSpace(dto.DiscountReason) ? null : dto.DiscountReason.Trim(),
                        dto.VatAmount,
                        TotalAmount = totalAmount,
                        DueAmount = totalAmount,
                        Status = BillStatus.Unpaid.ToString(),
                        CreatedByUserId = currentUserId.Value,
                        CreatedAt = now
                    },
                    transaction);

                foreach (var bi in normalizedItems)
                {
                    var insertedBillItemId = await connection.ExecuteScalarAsync<int>(
                        @"INSERT INTO BillItems (
                              BillId, ItemDescription, ItemType, ReferenceId, Quantity, UnitPrice, Amount
                          )
                          OUTPUT INSERTED.BillItemId
                          VALUES (
                              @BillId, @ItemDescription, @ItemType, @ReferenceId, @Quantity, @UnitPrice, @Amount
                          );",
                        new
                        {
                            BillId = newBillId,
                            bi.ItemDescription,
                            ItemType = bi.ItemType.ToString(),
                            bi.ReferenceId,
                            bi.Quantity,
                            bi.UnitPrice,
                            bi.Amount
                        },
                        transaction);

                    if (bi.ItemType == BillItemType.Medicine && bi.ReferenceId.HasValue)
                    {
                        await connection.ExecuteAsync(
                            @"UPDATE PharmacyOrderItems
                              SET BillItemId = @BillItemId
                              WHERE OrderItemId = @OrderItemId;",
                            new { BillItemId = insertedBillItemId, OrderItemId = bi.ReferenceId.Value },
                            transaction);
                    }
                }

                await transaction.CommitAsync();

                await _auditLogRepo.LogAsync(currentUserId, "Create", "Bill", newBillId.ToString(),
                    ipAddress: GetClientIp());
                await _auditLogRepo.SaveChangesAsync();

                return CreatedAtAction(nameof(GetBillById), new { id = newBillId },
                    new
                    {
                        BillId = newBillId,
                        BillCode = dto.BillCode.Trim(),
                        BillType = effectiveBillType.ToString(),
                        SubTotal = subTotal,
                        TotalAmount = totalAmount,
                        Message = "Bill created successfully."
                    });
            }
            catch
            {
                if (transaction.Connection != null)
                {
                    await transaction.RollbackAsync();
                }
                throw;
            }
        }

        // ── PUT /api/billing/bills/{id} ─────────────────────────────────
        [HttpPut("bills/{id}")]
        [Authorize(Roles = "Admin,Accountant")]
        public async Task<IActionResult> UpdateBill(int id, [FromBody] UpdateBillDto dto)
        {
            var bill = await _billingRepo.GetByIdAsync(id);
            if (bill == null)
                return NotFound(new { Message = "Bill not found." });

            bill.DiscountAmount = dto.DiscountAmount;
            bill.DiscountReason = dto.DiscountReason;
            bill.VatAmount = dto.VatAmount;
            bill.TotalAmount = bill.SubTotal - dto.DiscountAmount + dto.VatAmount;
            bill.DueAmount = bill.TotalAmount - bill.PaidAmount;

            if (bill.DueAmount <= 0)
                bill.Status = BillStatus.Paid;
            else if (bill.PaidAmount > 0)
                bill.Status = BillStatus.PartiallyPaid;

            _billingRepo.Update(bill);
            await _billingRepo.SaveChangesAsync();

            if (bill.Status == BillStatus.Paid)
            {
                await SyncSourceChargesOnBillPaidAsync(bill.BillId);
            }

            return Ok(new { Message = "Bill updated successfully." });
        }

        // ═════════════════════════════════════════════════════════════════
        //  PAYMENTS
        // ═════════════════════════════════════════════════════════════════

        // ── GET /api/billing/payments/bill/{billId} ─────────────────────
        [HttpGet("payments/bill/{billId}")]
        [Authorize(Roles = "Admin,Accountant,Receptionist")]
        public async Task<IActionResult> GetPaymentsByBill(int billId)
        {
            var payments = await _billingRepo.GetPaymentsByBillAsync(billId);
            return Ok(payments);
        }

        // ── GET /api/billing/payments/{id} ──────────────────────────────
        [HttpGet("payments/{id}")]
        [Authorize(Roles = "Admin,Accountant,Receptionist")]
        public async Task<IActionResult> GetPaymentById(int id)
        {
            var payment = await _billingRepo.GetPaymentByIdAsync(id);
            if (payment == null)
                return NotFound(new { Message = "Payment not found." });
            return Ok(payment);
        }

        // ── GET /api/billing/payments/daterange?from=xxx&to=xxx ─────────
        [HttpGet("payments/daterange")]
        [Authorize(Roles = "Admin,Accountant")]
        public async Task<IActionResult> GetPaymentsByDateRange([FromQuery] DateTime from, [FromQuery] DateTime to)
        {
            var payments = await _billingRepo.GetPaymentsByDateRangeAsync(from, to);
            return Ok(payments);
        }

        // ── GET /api/billing/payments/method/{method} ───────────────────
        [HttpGet("payments/method/{method}")]
        [Authorize(Roles = "Admin,Accountant")]
        public async Task<IActionResult> GetPaymentsByMethod(PaymentMethod method)
        {
            var payments = await _billingRepo.GetPaymentsByMethodAsync(method);
            return Ok(payments);
        }

        // ── POST /api/billing/payments ──────────────────────────────────
        [HttpPost("payments")]
        [Authorize(Roles = "Admin,Accountant,Receptionist")]
        public async Task<IActionResult> CreatePayment([FromBody] CreatePaymentDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            var bill = await _billingRepo.GetByIdAsync(dto.BillId);
            if (bill == null)
                return NotFound(new { Message = "Bill not found." });

            if (dto.Amount <= 0)
                return BadRequest(new { Message = "Payment amount must be greater than zero." });

            if (dto.Amount > bill.DueAmount)
                return BadRequest(new { Message = $"Payment amount ({dto.Amount}) exceeds due amount ({bill.DueAmount})." });

            var payment = new Payment
            {
                PaymentCode = dto.PaymentCode,
                BillId = dto.BillId,
                PaymentDate = DateTime.Now,
                Amount = dto.Amount,
                PaymentMethod = dto.PaymentMethod,
                TransactionReference = dto.TransactionReference,
                MFSAccountNumber = dto.MFSAccountNumber,
                Status = PaymentStatus.Success,
                ReceivedByUserId = GetCurrentUserId()!.Value,
                Notes = dto.Notes
            };

            await _billingRepo.AddPaymentAsync(payment);

            // Update bill
            bill.PaidAmount += dto.Amount;
            bill.DueAmount = bill.TotalAmount - bill.PaidAmount;
            bill.Status = bill.DueAmount <= 0 ? BillStatus.Paid : BillStatus.PartiallyPaid;
            _billingRepo.Update(bill);

            await _billingRepo.SaveChangesAsync();

            if (bill.Status == BillStatus.Paid)
            {
                await SyncSourceChargesOnBillPaidAsync(bill.BillId);
            }

            var userId = GetCurrentUserId();
            await _auditLogRepo.LogAsync(userId, "Create", "Payment", payment.PaymentId.ToString(),
                newValues: $"Amount:{dto.Amount}, Bill:{dto.BillId}", ipAddress: GetClientIp());
            await _auditLogRepo.SaveChangesAsync();

            return Ok(new
            {
                payment.PaymentId,
                payment.PaymentCode,
                payment.Amount,
                BillDueAmount = bill.DueAmount,
                BillStatus = bill.Status.ToString(),
                Message = "Payment recorded successfully."
            });
        }

        // ── Helpers ─────────────────────────────────────────────────────
        private async Task SyncSourceChargesOnBillPaidAsync(int billId)
        {
            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();
            await _billingHelper.SyncSourceChargesOnBillPaidAsync(connection, null, billId);
        }

        private int? GetCurrentUserId()
        {
            var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return claim != null ? int.Parse(claim) : null;
        }

        private string? GetClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString();
    }

  
   
}
