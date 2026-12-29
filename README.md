# Hospital Management System (HMS)

A full-stack Hospital Management System built with an **ASP.NET Core (.NET 9) Web API**, **SQL Server (`HMS_DB`)** using **Entity Framework Core + Dapper stored procedures**, and an **Angular 21** standalone frontend (with **Bootstrap 5.3** dark/light theming, **Chart.js**, and embedded **React 19** landing sections).

The system implements role-based hospital workflows across patient registration, appointment scheduling with doctor availability enforcement, inpatient admissions with bed/room transfer segments, laboratory orders & online reports, prescription-driven pharmacy dispensing with FEFO stock deduction, and a unified line-item billing engine with discharge payment guards.

---

## Key Modules & Features

### 1. Patients (`PatientController`, `/patients`)
- Registration and management with UHID (`PatientCode`), demographics, emergency contact/guardian details, allergies, and chronic conditions.
- Supports `HeightCm` / `WeightKg` persistence with live reactive BMI calculation (supporting `cm` and `m` unit toggling and null/zero/negative guards).
- Dedicated patient detail views and lookup endpoints for billing and clinical workflows.

### 2. Appointments & Doctor Availability (`AppointmentController`, `DoctorController`, `DepartmentController`, `/appointments`, `/doctors`, `/departments`)
- Department, doctor profile, qualification, fee, and schedule management.
- Enforces doctor active/availability status (`IsAvailable`) both on the backend (`POST /api/appointment`, returning `400 DOCTOR_UNAVAILABLE`) and across the booking UI, doctor directory/detail pages, and home-page booking widgets.

### 3. Admissions, Beds & Transfers (`WardController`, `/ward`)
- Room, ward, cabin, ICU/HDU, OT, and bed management with live status (`Available`, `Occupied`, `Maintenance`, `Reserved`).
- **No standalone invoice on admission**: Admitting a patient records a `BedAllocation` stay segment (with snapshotted `DailyRate`) rather than auto-creating a separate `Bill`.
- **Bed/Room/Cabin Transfers**: Transferring an active patient (`PUT /api/ward/allocations/{id}/transfer`) closes the old segment as `Transferred`, frees the old bed, and opens a linked active segment (`ParentAllocationId`) on the destination bed without discharging the patient.
- Per-segment settlement tracking (`IsPaid`, `PaidAt`) ensures already-paid segments are excluded from remaining balances and future bills.

### 4. Lab Orders, Results & Dashboard Sync (`LabController`, `/lab`, `/online-report`, `/dashboard`)
- Lab test catalog, lab orders (`Ordered`, `SampleCollected`, `InProgress`, `Completed`, `Cancelled`), result entry, verification, and online lab report portal (`/online-report`).
- `GET /api/lab/orders` returns all orders for management, while `GET /api/lab/orders/pending` (`sp_GetPendingLabOrders`) strictly excludes `Completed` orders.
- Completing an order via status change or result entry triggers reactive dashboard updates (`LabService.ordersChanged` signal and `/dashboard` navigation refresh) so pending counts clear immediately.

### 5. Pharmacy, Stock & Prescriptions (`PharmacyController`, `MedicalRecordController`, `/pharmacy`, `/medical-records`)
- Medicine catalog, categories, batch-level inventory (`MedicineStocks`), low-stock monitoring, and stock adjustments with `AuditLogs`.
- `sp_GetAllMedicines` and `sp_SearchMedicines` aggregate live `StockQuantity` and `ReorderLevel` from `MedicineStocks`.
- **Prescription View & Checkout**: Pharmacists can view doctor prescriptions with live stock and unit prices (`GET /api/medicalrecord/prescription`) and process checkout (`POST /api/pharmacy/purchase`) with transactional FEFO batch deduction.
- **No standalone bill on pharmacy checkout**: Purchased medicines are recorded as `PharmacyOrder` / `PharmacyOrderItem` records (`SourceType = "Pharmacy"`) with per-line-item settlement tracking (`DiscountAmount`, `PaidAmount`, `IsPaid`, `PaidAt`, `BillItemId`). Unpaid items flow into unified billing; optional immediate counter settlement marks items paid and excludes them from future bills.

### 6. Unified Billing & Discharge Payment Guard (`BillingController`, `HospitalBillingHelper`, `/billing`)
- **Unified Patient Lookup** (`GET /api/billing/patients/{patientId}/unified`): Aggregates billed and unbilled charges across **Appointments (`Consultation`)**, **Lab Tests (`LabTest`)**, **Room/Cabin Admissions (`RoomCharge`)**, **Pharmacy (`Medicine`)**, and **Other**, including stay segment statuses and counter-settled pharmacy items.
- **Eligible Unbilled Charges** (`GET /api/billing/patients/{patientId}/eligible-charges`): Surfaces only unpaid, unbilled line items with server-side concurrency locks (`IsolationLevel.Serializable`, `UPDLOCK, HOLDLOCK`) and deduplication checks (`409 Conflict` `CHARGE_UNAVAILABLE`).
- **Discharge Payment Guard** (`GET /api/ward/allocations/{id}/discharge-check`, `PUT /api/ward/allocations/{id}/discharge`): Blocks discharge (`400 OUTSTANDING_DUES`) whenever unpaid bills or unbilled charges remain, returning the exact remaining balance. Supports Admin-only override (`OverridePendingDues` + required `OverrideReason`) recorded in `DischargeNotes` and `AuditLogs`.
- **Supporting Modules**: JWT Authentication with refresh tokens (`AuthController`), User Management (`UserController`), Notifications (`NotificationController`), File Attachments (`FileController`), and Audit Logs (`AuditLogController`).

---

## Architecture & Tech Stack

```text
Final_HMS/
├── Hospital_Database/             # SQL Server full schema, stored procedures, seed & upgrade scripts
├── Hospital_Management_API/       # .NET 9 Web API (Controllers, Repositories, Services, EF Core, Dapper)
│   └── Hospital_Management_API/
│       ├── Controllers/           # 14 REST controllers (api/[controller])
│       ├── Interface/             # Repository & service interfaces
│       ├── Migrations/            # EF Core migrations & model snapshot
│       ├── Models/                # Entities, ApplicationDbContext, DTOs
│       ├── Repository/            # EF Core / Dapper repositories
│       ├── Services/              # HospitalBillingHelper & supporting services
│       ├── PrivateStorage/        # Created at startup (LabReports)
│       └── wwwroot/               # Static files (images/profiles, uploads)
└── Hospital_Frontend/             # Angular 21 standalone SPA (+ React 19 home components)
    └── src/
        ├── app/core/              # Auth/role guards, HTTP interceptor (key camelCasing), theme, i18n
        ├── app/features/          # Feature modules (billing, ward, pharmacy, lab, patients, etc.)
        ├── app/layout/            # App shell & navigation
        ├── app/shared/            # Shared modals, badges, pagination, loaders, pipes
        └── environments/          # environment.ts (apiUrl, serverUrl)
```

| Layer | Technology (from project files) |
| --- | --- |
| Backend | ASP.NET Core Web API (`net9.0`), Newtonsoft.Json (`StringEnumConverter`), Swashbuckle Swagger 9.0.6 |
| Auth | ASP.NET Core Identity + JWT Bearer (`Microsoft.AspNetCore.Authentication.JwtBearer` 9.0.20) |
| Data Access | Entity Framework Core 9.0.20 (SQL Server) + Dapper 2.1.89 (stored procedures & locking queries) |
| Database | Microsoft SQL Server (`HMS_DB`) |
| Frontend | Angular 21.2 (standalone components, signals, control flow), RxJS 7.8, TypeScript 5.9, React 19.3 |
| UI & Charts | Bootstrap 5.3.8 (`[data-bs-theme]` light/dark mode), Bootstrap Icons 1.13.2, Chart.js 4.5.1 |

---

## Database & Entity Notes

- **Unified Bill Line Items (`Bills`, `BillItems`, `Payments`)**:
  - `BillType`: `Appointment`, `LabTest`, `Pharmacy`, `Admission`, `Combined`
  - `BillStatus`: `Unpaid`, `PartiallyPaid`, `Paid`, `Cancelled`
  - `BillItemType`: `Consultation`, `LabTest`, `Medicine`, `RoomCharge`, `Other`
  - `PaymentMethod`: `Cash`, `Card`, `bKash`, `Nagad`, `Rocket`, `BankTransfer`
  - Admissions and pharmacy checkouts do **not** auto-create standalone `Bills`. Instead, pending items are pulled into bills via `GetEligibleChargesListAsync` and linked back via `ReferenceId` (`AppointmentId`, `LabOrderItemId`, `AllocationId`, or `OrderItemId` + `PharmacyOrderItems.BillItemId`).
- **Inpatient Stay Segments (`BedAllocations`)**:
  - Tracks `ParentAllocationId` (chains bed/room transfers into one continuous episode), `DailyRate` (rate snapshot at admission/transfer), `Status` (`Active`, `Transferred`, `Discharged`), `IsPaid`, and `PaidAt`.
  - `HospitalBillingHelper.GetAdmissionSegmentsAsync` computes days and charges per segment and excludes already-paid segments from unbilled totals and discharge dues.
- **Pharmacy Line-Item Settlement (`PharmacyOrders`, `PharmacyOrderItems`)**:
  - Tracks `DiscountAmount`, `PaidAmount`, `IsPaid`, `PaidAt`, and `BillItemId` (indexed) per `PharmacyOrderItem`, rolled up to `PharmacyOrders.PaidAmount`, `IsPaid`, and `PaidAt`.
  - Counter-settled items (`PayNowAmount > 0` at checkout) are marked paid without creating an invoice, excluded from `eligible-charges` and `RemainingBalance`, and shown in the unified patient ledger as `PHARMACY-PAID`.
- **Patient Vitals**:
  - `Patients` includes nullable `HeightCm` (`decimal(5,2)`) and `WeightKg` (`decimal(5,2)`). `Bmi` is `[NotMapped]` on the entity and computed in SQL inside `sp_GetPatientById`.
- **EF Core Migrations** (`Hospital_Management_API/Hospital_Management_API/Migrations/`):
  - `20261007073500_init`
  - `20261221000000_AddPatientHeightWeight`
  - `20261224000000_AddAdmissionSegmentTracking`
  - `20261229000000_AddPharmacyItemSettlementTracking`
- **SQL Upgrade / Schema Scripts** (`Hospital_Database/`):
  - `HMS_Full_Database_And_StoredProcedures.sql` — full database schema and stored procedures.
  - `HMS_Upgrade_Fixes.sql` — idempotent upgrade script applying column additions, indexes, backfills, and updated stored procedures (`sp_GetPatientById`, `sp_GetPrescriptionWithItems`, `sp_GetAllMedicines`, `sp_SearchMedicines`, `sp_GetPendingLabOrders`, `sp_GetAvailableBeds`, `sp_GetActiveAllocations`, `sp_GetPharmacyOrderWithItems`).
  - `HMS_Bangladesh_Verified_Seed.sql` — seed script for initial hospital data.
  - `Doctor_UserId_Nullable_Migration.sql`, `Fix_Corrupted_Bangla_Names_SSMS.sql` — maintenance/legacy SQL helpers.

---

## Local Setup & Run Instructions

### Prerequisites
- [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)
- [Node.js](https://nodejs.org/) (LTS) & npm (project specifies `npm@11.19.0`)
- SQL Server instance with `sqlcmd` or SSMS

### 1. Database Setup
Create the `HMS_DB` database on your SQL Server instance, then run the schema, stored procedures, and seed scripts (in order):

```powershell
sqlcmd -I -S <YOUR_SQL_SERVER_INSTANCE> -d HMS_DB -E -C -i Hospital_Database\HMS_Full_Database_And_StoredProcedures.sql -b
sqlcmd -I -S <YOUR_SQL_SERVER_INSTANCE> -d HMS_DB -E -C -i Hospital_Database\HMS_Bangladesh_Verified_Seed.sql -b
sqlcmd -I -S <YOUR_SQL_SERVER_INSTANCE> -d HMS_DB -E -C -i Hospital_Database\HMS_Upgrade_Fixes.sql -b
```

*(If creating a fresh database purely via EF Core migrations instead of the full SQL script, run `dotnet ef database update` inside `Hospital_Management_API/Hospital_Management_API`, then run `HMS_Upgrade_Fixes.sql` to install the required stored procedures.)*

### 2. Backend Configuration & Run
Copy `Hospital_Management_API/Hospital_Management_API/appsettings.Example.json` to `appsettings.json` (or override via user-secrets / environment variables) and update:

```json
{
  "ConnectionStrings": {
    "con": "Server=YOUR_SQL_SERVER_INSTANCE;Database=HMS_DB;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True"
  },
  "JwtSettings": {
    "SecretKey": "REPLACE_WITH_A_STRONG_SECRET_KEY_AT_LEAST_32_CHARS",
    "Issuer": "HMS_API",
    "Audience": "HMS_Client",
    "AccessTokenExpirationMinutes": 60,
    "RefreshTokenExpirationDays": 7
  }
}
```

Environment variable equivalents (ASP.NET Core `__` convention):
- `ConnectionStrings__con`
- `JwtSettings__SecretKey`
- `JwtSettings__Issuer`
- `JwtSettings__Audience`
- `JwtSettings__AccessTokenExpirationMinutes`
- `JwtSettings__RefreshTokenExpirationDays`
- `ASPNETCORE_ENVIRONMENT` (`Development` enables Swagger UI at `/swagger`)

Start the API (listens on `http://localhost:5169` per `Properties/launchSettings.json`):

```powershell
cd Hospital_Management_API\Hospital_Management_API
dotnet restore
dotnet run
```

### 3. Frontend Setup & Run
Verify `Hospital_Frontend/src/environments/environment.ts` points to your running API (`apiUrl: 'http://localhost:5169/api'`, `serverUrl: 'http://localhost:5169'`).

```powershell
cd Hospital_Frontend
npm install
npm start
```

Production build:

```powershell
npm run build
```

---

## API Overview & Documentation

In `Development` mode, interactive OpenAPI/Swagger documentation (with JWT Bearer support) is served at:

- `http://localhost:5169/swagger`

Key controllers under `api/`:
`Auth`, `User`, `Department`, `Doctor`, `Patient`, `Appointment`, `MedicalRecord`, `Pharmacy`, `Lab`, `Billing`, `Ward`, `Notification`, `AuditLog`, `File`.

Notable endpoints for unified billing & clinical workflows:
- `GET /api/billing/patients/{patientId}/unified`
- `GET /api/billing/patients/{patientId}/eligible-charges`
- `POST /api/billing/bills` & `POST /api/billing/payments`
- `GET /api/ward/allocations/{id}/discharge-check`
- `PUT /api/ward/allocations/{id}/discharge`
- `PUT /api/ward/allocations/{id}/transfer`
- `GET /api/medicalrecord/prescription` (`?dispensed=true|false`)
- `POST /api/pharmacy/purchase`
- `GET /api/lab/orders` & `GET /api/lab/orders/pending`

---

## Screenshots

> _Placeholder — add UI screenshots here before publishing:_
> - Dashboard (Light & Dark Mode)
> - Unified Patient Billing & New Bill Lookup
> - Inpatient Admissions, Bed Transfer Modal & Discharge Guard
> - Pharmacy Prescription Checkout & Stock Inventory
> - Appointment Booking & Doctor Availability

---

## Known Limitations

- **Mixed Schema Management**: Existing local `HMS_DB` setups rely on `HMS_Full_Database_And_StoredProcedures.sql` and `HMS_Upgrade_Fixes.sql` alongside EF Core migrations for stored procedures and backfills.
- **Development CORS & HTTPS**: `Program.cs` currently configures `AllowAnyOrigin()` (`EnableCors`) and `RequireHttpsMetadata = false` for local development; tighten CORS origins and enable HTTPS enforcement before production deployment.
- **Legacy `BillItems` References**: Older `Medicine` `BillItems` rows created before `BillItemId` linking are handled via idempotent SQL backfill in `HMS_Upgrade_Fixes.sql`.
- **Single-Server Local Storage**: Profile images (`wwwroot/images/profiles`), uploads (`wwwroot/uploads`), and lab reports (`PrivateStorage/LabReports`) are stored on local disk.

---

## License

_Add your repository license here (e.g., MIT)._
