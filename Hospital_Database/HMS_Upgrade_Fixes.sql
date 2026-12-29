-- =====================================================================================
--  HMS Idempotent Upgrade Script
--  Applies schema columns (Patient HeightCm / WeightKg) and updated stored procedures
--  for Pharmacy stock aggregation, Prescription details, Pending Lab Orders sync,
--  and Inpatient Admission daily rate projection.
-- =====================================================================================

IF COL_LENGTH('dbo.Patients', 'HeightCm') IS NULL
BEGIN
    ALTER TABLE dbo.Patients ADD HeightCm DECIMAL(5,2) NULL;
END
GO

IF COL_LENGTH('dbo.Patients', 'WeightKg') IS NULL
BEGIN
    ALTER TABLE dbo.Patients ADD WeightKg DECIMAL(5,2) NULL;
END
GO

CREATE OR ALTER PROCEDURE sp_GetPatientById
    @PatientId INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT PatientId, UserId, PatientCode,
           FirstName, LastName, FirstNameBangla, LastNameBangla,
           DateOfBirth, Gender, BloodGroup,
           NIDNumber, BirthCertificateNumber,
           Religion, MaritalStatus, Occupation,
           PhoneNumber, AlternatePhoneNumber, Email,
           PresentDivision, PresentDistrict, PresentUpazila, PresentAddressLine,
           PermanentDivision, PermanentDistrict, PermanentUpazila, PermanentAddressLine,
           GuardianName, GuardianRelation, GuardianPhone,
           EmergencyContactName, EmergencyContactRelation, EmergencyContactPhone,
           Allergies, ChronicConditions, HeightCm, WeightKg,
           CASE WHEN HeightCm > 0 AND WeightKg > 0
                THEN CAST(ROUND(WeightKg / POWER(HeightCm / 100.0, 2), 1) AS DECIMAL(5,1))
                ELSE NULL END AS Bmi,
           IsActive, RegisteredAt
    FROM Patients
    WHERE PatientId = @PatientId AND IsDeleted = 0;
END
GO

CREATE OR ALTER PROCEDURE sp_GetPrescriptionWithItems
    @PrescriptionId INT
AS
BEGIN
    SET NOCOUNT ON;

    -- Result set 1: Prescription header
    SELECT pr.PrescriptionId, pr.PrescriptionCode, pr.MedicalRecordId,
           pr.PatientId, p.PatientCode, p.PhoneNumber AS PatientPhone,
           p.FirstName + ' ' + p.LastName AS PatientName,
           pr.DoctorId,
           d.FirstName + ' ' + d.LastName AS DoctorName,
           pr.PrescriptionDate, pr.AdviceNotes,
           pr.FollowUpDate, pr.IsDispensed, pr.CreatedAt
    FROM Prescriptions pr
    INNER JOIN Patients p ON pr.PatientId = p.PatientId
    INNER JOIN Doctors d  ON pr.DoctorId  = d.DoctorId
    WHERE pr.PrescriptionId = @PrescriptionId;

    -- Result set 2: Items
    SELECT pi.PrescriptionItemId, pi.MedicineId,
           m.MedicineName, m.GenericName, m.Strength, m.Form, m.UnitPrice,
           ISNULL((
               SELECT SUM(CASE WHEN ms.QuantityInStock > 0 THEN ms.QuantityInStock ELSE 0 END)
               FROM MedicineStocks ms
               WHERE ms.MedicineId = m.MedicineId
           ), 0) AS AvailableStock,
           pi.DosageInstruction, pi.Frequency, pi.Duration,
           pi.Quantity, pi.Instructions, pi.Route
    FROM PrescriptionItems pi
    INNER JOIN Medicines m ON pi.MedicineId = m.MedicineId
    WHERE pi.PrescriptionId = @PrescriptionId;
END
GO

CREATE OR ALTER PROCEDURE sp_GetAllMedicines
AS
BEGIN
    SET NOCOUNT ON;
    SELECT m.MedicineId, m.MedicineName, m.GenericName, m.BrandName,
           m.Manufacturer, m.CategoryId, mc.CategoryName,
           m.Strength, m.Form, m.UnitPrice, m.UnitsPerStrip,
           m.RequiresPrescription, m.IsActive, m.DrugRegistrationNumber,
           ISNULL(st.StockQuantity, 0) AS StockQuantity,
           ISNULL(st.ReorderLevel, 10) AS ReorderLevel
    FROM Medicines m
    INNER JOIN MedicineCategories mc ON m.CategoryId = mc.CategoryId
    LEFT JOIN (
        SELECT MedicineId,
               SUM(CASE WHEN QuantityInStock > 0 THEN QuantityInStock ELSE 0 END) AS StockQuantity,
               MAX(ReorderLevel) AS ReorderLevel
        FROM MedicineStocks
        GROUP BY MedicineId
    ) st ON m.MedicineId = st.MedicineId
    WHERE m.IsDeleted = 0
    ORDER BY m.MedicineName;
END
GO

CREATE OR ALTER PROCEDURE sp_SearchMedicines
    @SearchTerm NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT m.MedicineId, m.MedicineName, m.GenericName, m.BrandName,
           m.Manufacturer, m.CategoryId, mc.CategoryName,
           m.Strength, m.Form, m.UnitPrice, m.UnitsPerStrip,
           m.RequiresPrescription, m.IsActive, m.DrugRegistrationNumber,
           ISNULL(st.StockQuantity, 0) AS StockQuantity,
           ISNULL(st.ReorderLevel, 10) AS ReorderLevel
    FROM Medicines m
    INNER JOIN MedicineCategories mc ON m.CategoryId = mc.CategoryId
    LEFT JOIN (
        SELECT MedicineId,
               SUM(CASE WHEN QuantityInStock > 0 THEN QuantityInStock ELSE 0 END) AS StockQuantity,
               MAX(ReorderLevel) AS ReorderLevel
        FROM MedicineStocks
        GROUP BY MedicineId
    ) st ON m.MedicineId = st.MedicineId
    WHERE m.IsDeleted = 0
      AND (m.MedicineName LIKE '%' + @SearchTerm + '%'
        OR m.GenericName  LIKE '%' + @SearchTerm + '%'
        OR m.BrandName    LIKE '%' + @SearchTerm + '%')
    ORDER BY m.MedicineName;
END
GO

CREATE OR ALTER PROCEDURE sp_GetPendingLabOrders
AS
BEGIN
    SET NOCOUNT ON;
    SELECT lo.LabOrderId, lo.LabOrderCode,
           lo.PatientId,
           p.FirstName + ' ' + p.LastName AS PatientName, p.PatientCode,
           lo.DoctorId,
           d.FirstName + ' ' + d.LastName AS DoctorName,
           lo.OrderDate, lo.Status, lo.TotalAmount, lo.IsPaid,
           lo.SampleCollectedAt, lo.SampleCollectedBy
    FROM LabOrders lo
    INNER JOIN Patients p ON lo.PatientId = p.PatientId
    INNER JOIN Doctors d  ON lo.DoctorId  = d.DoctorId
    WHERE lo.Status IN ('Ordered', 'SampleCollected', 'InProgress')
    ORDER BY
        CASE lo.Status
            WHEN 'Ordered'         THEN 1
            WHEN 'SampleCollected' THEN 2
            WHEN 'InProgress'      THEN 3
            ELSE 4
        END,
        lo.OrderDate DESC;
END
GO

CREATE OR ALTER PROCEDURE sp_GetAvailableBeds
AS
BEGIN
    SET NOCOUNT ON;
    SELECT b.BedId, b.BedNumber, b.BedType,
           ISNULL(NULLIF(b.DailyChargeAmount, 0), r.DailyChargeAmount) AS DailyChargeAmount,
           r.RoomId, r.RoomNumber, r.RoomType, r.FloorNumber,
           d.DepartmentName
    FROM Beds b
    INNER JOIN Rooms r       ON b.RoomId       = r.RoomId
    LEFT JOIN  Departments d ON r.DepartmentId = d.DepartmentId
    WHERE b.Status = 'Available' AND r.IsActive = 1
    ORDER BY r.FloorNumber, r.RoomNumber, b.BedNumber;
END
GO

IF COL_LENGTH('dbo.BedAllocations', 'ParentAllocationId') IS NULL
BEGIN
    ALTER TABLE dbo.BedAllocations ADD ParentAllocationId INT NULL;
END
GO

IF COL_LENGTH('dbo.BedAllocations', 'DailyRate') IS NULL
BEGIN
    ALTER TABLE dbo.BedAllocations ADD DailyRate DECIMAL(10,2) NULL;
END
GO

IF COL_LENGTH('dbo.BedAllocations', 'IsPaid') IS NULL
BEGIN
    ALTER TABLE dbo.BedAllocations ADD IsPaid BIT NOT NULL CONSTRAINT DF_BedAllocations_IsPaid DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.BedAllocations', 'PaidAt') IS NULL
BEGIN
    ALTER TABLE dbo.BedAllocations ADD PaidAt DATETIME2 NULL;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_BedAllocations_ParentAllocationId' AND object_id = OBJECT_ID('dbo.BedAllocations'))
BEGIN
    CREATE INDEX IX_BedAllocations_ParentAllocationId ON dbo.BedAllocations(ParentAllocationId);
END
GO

-- Backfill DailyRate and IsPaid on existing stay segments idempotently
UPDATE ba
SET ba.DailyRate = ISNULL(NULLIF(b.DailyChargeAmount, 0), r.DailyChargeAmount)
FROM dbo.BedAllocations ba
INNER JOIN dbo.Beds b ON ba.BedId = b.BedId
INNER JOIN dbo.Rooms r ON b.RoomId = r.RoomId
WHERE ba.DailyRate IS NULL;
GO

UPDATE ba
SET ba.IsPaid = 1,
    ba.PaidAt = ISNULL(ba.PaidAt, SYSUTCDATETIME())
FROM dbo.BedAllocations ba
WHERE ba.IsPaid = 0
  AND EXISTS (
      SELECT 1
      FROM dbo.BillItems bi
      INNER JOIN dbo.Bills bl ON bi.BillId = bl.BillId
      WHERE bi.ItemType = 'RoomCharge'
        AND bi.ReferenceId = ba.AllocationId
        AND bl.Status = 'Paid'
  );
GO

CREATE OR ALTER PROCEDURE sp_GetActiveAllocations
AS
BEGIN
    SET NOCOUNT ON;
    SELECT ba.AllocationId, ba.BedId,
           b.BedNumber,
           ISNULL(NULLIF(ba.DailyRate, 0), ISNULL(NULLIF(b.DailyChargeAmount, 0), r.DailyChargeAmount)) AS DailyChargeAmount,
           r.RoomNumber, r.RoomType, r.FloorNumber,
           ba.PatientId,
           p.PatientCode,
           p.FirstName + ' ' + p.LastName AS PatientName,
           ba.AdmittedByDoctorId,
           doc.FirstName + ' ' + doc.LastName AS DoctorName,
           ba.AdmissionDate, ba.ExpectedDischargeDate, ba.ActualDischargeDate,
           ba.AdmissionReason, ba.DischargeNotes, ba.Status,
           ba.ParentAllocationId, ba.IsPaid, ba.PaidAt,
           CASE
               WHEN ba.ActualDischargeDate IS NOT NULL THEN CASE WHEN DATEDIFF(DAY, ba.AdmissionDate, ba.ActualDischargeDate) < 1 THEN 1 ELSE DATEDIFF(DAY, ba.AdmissionDate, ba.ActualDischargeDate) END
               WHEN ba.ExpectedDischargeDate IS NOT NULL AND CAST(ba.ExpectedDischargeDate AS DATE) > CAST(GETDATE() AS DATE) THEN CASE WHEN DATEDIFF(DAY, ba.AdmissionDate, ba.ExpectedDischargeDate) < 1 THEN 1 ELSE DATEDIFF(DAY, ba.AdmissionDate, ba.ExpectedDischargeDate) END
               ELSE CASE WHEN DATEDIFF(DAY, ba.AdmissionDate, GETDATE()) < 1 THEN 1 ELSE DATEDIFF(DAY, ba.AdmissionDate, GETDATE()) END
           END AS StayDays
    FROM BedAllocations ba
    INNER JOIN Beds b     ON ba.BedId      = b.BedId
    INNER JOIN Rooms r    ON b.RoomId      = r.RoomId
    INNER JOIN Patients p ON ba.PatientId  = p.PatientId
    LEFT JOIN  Doctors doc ON ba.AdmittedByDoctorId = doc.DoctorId
    ORDER BY
        CASE WHEN ba.Status = 'Active' THEN 0 WHEN ba.Status = 'Transferred' THEN 1 ELSE 2 END,
        ba.AdmissionDate DESC,
        ba.AllocationId DESC;
END
GO

-- =====================================================================================
--  Pharmacy Line-Item Settlement & BillItem Linking Tracking
-- =====================================================================================
IF COL_LENGTH('dbo.PharmacyOrders', 'IsPaid') IS NULL
BEGIN
    ALTER TABLE dbo.PharmacyOrders ADD IsPaid BIT NOT NULL CONSTRAINT DF_PharmacyOrders_IsPaid DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.PharmacyOrders', 'PaidAt') IS NULL
BEGIN
    ALTER TABLE dbo.PharmacyOrders ADD PaidAt DATETIME2 NULL;
END
GO

IF COL_LENGTH('dbo.PharmacyOrderItems', 'DiscountAmount') IS NULL
BEGIN
    ALTER TABLE dbo.PharmacyOrderItems ADD DiscountAmount DECIMAL(10,2) NOT NULL CONSTRAINT DF_PharmacyOrderItems_DiscountAmount DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.PharmacyOrderItems', 'PaidAmount') IS NULL
BEGIN
    ALTER TABLE dbo.PharmacyOrderItems ADD PaidAmount DECIMAL(10,2) NOT NULL CONSTRAINT DF_PharmacyOrderItems_PaidAmount DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.PharmacyOrderItems', 'IsPaid') IS NULL
BEGIN
    ALTER TABLE dbo.PharmacyOrderItems ADD IsPaid BIT NOT NULL CONSTRAINT DF_PharmacyOrderItems_IsPaid DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.PharmacyOrderItems', 'PaidAt') IS NULL
BEGIN
    ALTER TABLE dbo.PharmacyOrderItems ADD PaidAt DATETIME2 NULL;
END
GO

IF COL_LENGTH('dbo.PharmacyOrderItems', 'BillItemId') IS NULL
BEGIN
    ALTER TABLE dbo.PharmacyOrderItems ADD BillItemId INT NULL;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_PharmacyOrderItems_BillItemId' AND object_id = OBJECT_ID('dbo.PharmacyOrderItems'))
BEGIN
    CREATE INDEX IX_PharmacyOrderItems_BillItemId ON dbo.PharmacyOrderItems(BillItemId);
END
GO

-- Backfill legacy BillItemId links & IsPaid flags idempotently
UPDATE poi
SET poi.BillItemId = bi.BillItemId
FROM dbo.PharmacyOrderItems poi
INNER JOIN dbo.PharmacyOrders po ON poi.PharmacyOrderId = po.PharmacyOrderId
INNER JOIN dbo.Medicines m ON poi.MedicineId = m.MedicineId
INNER JOIN dbo.BillItems bi ON bi.ItemType = 'Medicine'
    AND (bi.ReferenceId = poi.OrderItemId OR bi.ReferenceId = po.PharmacyOrderId)
    AND bi.ItemDescription LIKE '%' + m.MedicineName + '%'
INNER JOIN dbo.Bills bl ON bi.BillId = bl.BillId
WHERE poi.BillItemId IS NULL
  AND bl.Status <> 'Cancelled';
GO

UPDATE po
SET po.IsPaid = 1,
    po.PaidAt = ISNULL(po.PaidAt, SYSUTCDATETIME())
FROM dbo.PharmacyOrders po
WHERE po.IsPaid = 0
  AND (
      (po.TotalAmount - po.DiscountAmount) <= po.PaidAmount
      OR EXISTS (
          SELECT 1
          FROM dbo.BillItems bi
          INNER JOIN dbo.Bills bl ON bi.BillId = bl.BillId
          WHERE bl.Status = 'Paid'
            AND bi.ItemType = 'Medicine'
            AND bi.ReferenceId = po.PharmacyOrderId
      )
  );
GO

UPDATE poi
SET poi.IsPaid = 1,
    poi.PaidAmount = CASE WHEN poi.Subtotal - poi.DiscountAmount > poi.PaidAmount THEN poi.Subtotal - poi.DiscountAmount ELSE poi.PaidAmount END,
    poi.PaidAt = ISNULL(poi.PaidAt, SYSUTCDATETIME())
FROM dbo.PharmacyOrderItems poi
INNER JOIN dbo.PharmacyOrders po ON poi.PharmacyOrderId = po.PharmacyOrderId
WHERE poi.IsPaid = 0
  AND (
      po.IsPaid = 1
      OR EXISTS (
          SELECT 1
          FROM dbo.BillItems bi
          INNER JOIN dbo.Bills bl ON bi.BillId = bl.BillId
          WHERE bl.Status = 'Paid'
            AND (bi.BillItemId = poi.BillItemId OR (bi.ItemType = 'Medicine' AND bi.ReferenceId = poi.OrderItemId))
      )
  );
GO

CREATE OR ALTER PROCEDURE sp_GetPharmacyOrderWithItems
    @OrderId INT
AS
BEGIN
    SET NOCOUNT ON;

    -- Result set 1: Order header
    SELECT po.PharmacyOrderId, po.OrderCode,
           po.PatientId,
           p.FirstName + ' ' + p.LastName AS PatientName, p.PatientCode,
           po.PrescriptionId, po.OrderDate,
           po.TotalAmount, po.DiscountAmount, po.PaidAmount,
           po.IsPaid, po.PaidAt,
           po.Status, po.ProcessedByUserId, po.CreatedAt
    FROM PharmacyOrders po
    LEFT JOIN Patients p ON po.PatientId = p.PatientId
    WHERE po.PharmacyOrderId = @OrderId;

    -- Result set 2: Items
    SELECT poi.OrderItemId, poi.MedicineId,
           m.MedicineName, m.GenericName, m.Strength,
           poi.Quantity, poi.UnitPrice, poi.Subtotal,
           poi.DiscountAmount, poi.PaidAmount, poi.IsPaid, poi.PaidAt, poi.BillItemId
    FROM PharmacyOrderItems poi
    INNER JOIN Medicines m ON poi.MedicineId = m.MedicineId
    WHERE poi.PharmacyOrderId = @OrderId;
END
GO
