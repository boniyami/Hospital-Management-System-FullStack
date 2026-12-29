using System.Data;
using System.Security.Claims;
using Dapper;
using HMS.Data;
using HMS.Data.Entities;
using HMS.Interface;
using HMS.Services;
using Hospital_Management_API.Models.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace HMS.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class WardController : ControllerBase
    {
        private readonly IWardRepository _wardRepo;
        private readonly IAuditLogRepository _auditLogRepo;
        private readonly HospitalBillingHelper _billingHelper;
        private readonly string _connectionString;

        public WardController(
            IWardRepository wardRepo,
            IAuditLogRepository auditLogRepo,
            HospitalBillingHelper billingHelper,
            IConfiguration configuration)
        {
            _wardRepo = wardRepo;
            _auditLogRepo = auditLogRepo;
            _billingHelper = billingHelper;
            _connectionString = configuration.GetConnectionString("con")!;
        }

        // ═════════════════════════════════════════════════════════════════
        //  ROOMS
        // ═════════════════════════════════════════════════════════════════

        // ── GET /api/ward/rooms ─────────────────────────────────────────
        [HttpGet("rooms")]
        [Authorize(Roles = "Admin,Doctor,Receptionist,Nurse")]
        public async Task<IActionResult> GetAllRooms()
        {
            using var connection = new SqlConnection(_connectionString);
            var rooms = await connection.QueryAsync(
                "sp_GetAllRooms",
                commandType: CommandType.StoredProcedure);
            return Ok(rooms);
        }

        // ── GET /api/ward/rooms/{id} ────────────────────────────────────
        [HttpGet("rooms/{id}")]
        [Authorize(Roles = "Admin,Doctor,Receptionist,Nurse")]
        public async Task<IActionResult> GetRoomById(int id)
        {
            var room = await _wardRepo.GetRoomWithBedsAsync(id);
            if (room == null)
                return NotFound(new { Message = "Room not found." });
            return Ok(room);
        }

        // ── GET /api/ward/rooms/type/{roomType} ─────────────────────────
        [HttpGet("rooms/type/{roomType}")]
        [Authorize(Roles = "Admin,Doctor,Receptionist,Nurse")]
        public async Task<IActionResult> GetRoomsByType(RoomType roomType)
        {
            var rooms = await _wardRepo.GetByTypeAsync(roomType);
            return Ok(rooms);
        }

        // ── GET /api/ward/rooms/department/{departmentId} ───────────────
        [HttpGet("rooms/department/{departmentId}")]
        [Authorize(Roles = "Admin,Doctor,Receptionist,Nurse")]
        public async Task<IActionResult> GetRoomsByDepartment(int departmentId)
        {
            var rooms = await _wardRepo.GetByDepartmentAsync(departmentId);
            return Ok(rooms);
        }

        // ── POST /api/ward/rooms ────────────────────────────────────────
        [HttpPost("rooms")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> CreateRoom([FromBody] CreateRoomDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            var existing = await _wardRepo.GetByRoomNumberAsync(dto.RoomNumber);
            if (existing != null)
                return BadRequest(new { Message = "Room number already exists." });

            var room = new Room
            {
                RoomNumber = dto.RoomNumber,
                RoomType = dto.RoomType,
                FloorNumber = dto.FloorNumber,
                DepartmentId = dto.DepartmentId,
                Capacity = dto.Capacity,
                DailyChargeAmount = dto.DailyChargeAmount,
                IsActive = true
            };

            await _wardRepo.AddAsync(room);
            await _wardRepo.SaveChangesAsync();

            var userId = GetCurrentUserId();
            await _auditLogRepo.LogAsync(userId, "Create", "Room", room.RoomId.ToString(),
                ipAddress: GetClientIp());
            await _auditLogRepo.SaveChangesAsync();

            return CreatedAtAction(nameof(GetRoomById), new { id = room.RoomId },
                new { room.RoomId, Message = "Room created successfully." });
        }

        // ── PUT /api/ward/rooms/{id} ────────────────────────────────────
        [HttpPut("rooms/{id}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> UpdateRoom(int id, [FromBody] UpdateRoomDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            var room = await _wardRepo.GetByIdAsync(id);
            if (room == null)
                return NotFound(new { Message = "Room not found." });

            room.RoomType = dto.RoomType;
            room.FloorNumber = dto.FloorNumber;
            room.DepartmentId = dto.DepartmentId;
            room.Capacity = dto.Capacity;
            room.DailyChargeAmount = dto.DailyChargeAmount;
            room.IsActive = dto.IsActive;

            _wardRepo.Update(room);
            await _wardRepo.SaveChangesAsync();

            return Ok(new { Message = "Room updated successfully." });
        }

        // ═════════════════════════════════════════════════════════════════
        //  BEDS
        // ═════════════════════════════════════════════════════════════════

        // ── GET /api/ward/beds/available ─────────────────────────────────
        [HttpGet("beds/available")]
        [Authorize(Roles = "Admin,Doctor,Receptionist,Nurse")]
        public async Task<IActionResult> GetAvailableBeds()
        {
            using var connection = new SqlConnection(_connectionString);
            var beds = await connection.QueryAsync(
                "sp_GetAvailableBeds",
                commandType: CommandType.StoredProcedure);
            return Ok(beds);
        }

        // ── GET /api/ward/beds/{id} ─────────────────────────────────────
        [HttpGet("beds/{id}")]
        [Authorize(Roles = "Admin,Doctor,Receptionist,Nurse")]
        public async Task<IActionResult> GetBedById(int id)
        {
            var bed = await _wardRepo.GetBedByIdAsync(id);
            if (bed == null)
                return NotFound(new { Message = "Bed not found." });
            return Ok(bed);
        }

        // ── GET /api/ward/beds/room/{roomId} ────────────────────────────
        [HttpGet("beds/room/{roomId}")]
        [Authorize(Roles = "Admin,Doctor,Receptionist,Nurse")]
        public async Task<IActionResult> GetBedsByRoom(int roomId)
        {
            var beds = await _wardRepo.GetBedsByRoomAsync(roomId);
            return Ok(beds);
        }

        // ── GET /api/ward/beds/status/{status} ──────────────────────────
        [HttpGet("beds/status/{status}")]
        [Authorize(Roles = "Admin,Doctor,Receptionist,Nurse")]
        public async Task<IActionResult> GetBedsByStatus(BedStatus status)
        {
            var beds = await _wardRepo.GetBedsByStatusAsync(status);
            return Ok(beds);
        }

        // ── POST /api/ward/beds ─────────────────────────────────────────
        [HttpPost("beds")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> CreateBed([FromBody] CreateBedDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            var bed = new Bed
            {
                RoomId = dto.RoomId,
                BedNumber = dto.BedNumber,
                BedType = dto.BedType,
                DailyChargeAmount = dto.DailyChargeAmount,
                Status = BedStatus.Available
            };

            await _wardRepo.AddBedAsync(bed);
            await _wardRepo.SaveChangesAsync();

            return Ok(new { bed.BedId, Message = "Bed created successfully." });
        }

        // ── PUT /api/ward/beds/{id} ─────────────────────────────────────
        [HttpPut("beds/{id}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> UpdateBed(int id, [FromBody] UpdateBedDto dto)
        {
            var bed = await _wardRepo.GetBedByIdAsync(id);
            if (bed == null)
                return NotFound(new { Message = "Bed not found." });

            bed.BedType = dto.BedType;
            bed.DailyChargeAmount = dto.DailyChargeAmount;
            bed.Status = dto.Status;

            _wardRepo.UpdateBed(bed);
            await _wardRepo.SaveChangesAsync();

            return Ok(new { Message = "Bed updated successfully." });
        }

        // ── DELETE /api/ward/beds/{id} ──────────────────────────────────
        [HttpDelete("beds/{id}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DeleteBed(int id)
        {
            var bed = await _wardRepo.GetBedByIdAsync(id);
            if (bed == null)
                return NotFound(new { Message = "Bed not found." });

            if (bed.Status == BedStatus.Occupied)
                return BadRequest(new { Message = "Cannot delete an occupied bed." });

            _wardRepo.RemoveBed(bed);
            await _wardRepo.SaveChangesAsync();

            return Ok(new { Message = "Bed deleted successfully." });
        }

        // ═════════════════════════════════════════════════════════════════
        //  BED ALLOCATIONS
        // ═════════════════════════════════════════════════════════════════

        // ── GET /api/ward/allocations/active ────────────────────────────
        [HttpGet("allocations/active")]
        [Authorize(Roles = "Admin,Doctor,Receptionist,Nurse")]
        public async Task<IActionResult> GetActiveAllocations()
        {
            using var connection = new SqlConnection(_connectionString);
            var allocations = await connection.QueryAsync(
                "sp_GetActiveAllocations",
                commandType: CommandType.StoredProcedure);
            return Ok(allocations);
        }

        // ── GET /api/ward/allocations/{id} ──────────────────────────────
        [HttpGet("allocations/{id}")]
        [Authorize(Roles = "Admin,Doctor,Receptionist,Nurse")]
        public async Task<IActionResult> GetAllocationById(int id)
        {
            var allocation = await _wardRepo.GetAllocationByIdAsync(id);
            if (allocation == null)
                return NotFound(new { Message = "Allocation not found." });
            return Ok(allocation);
        }

        // ── GET /api/ward/allocations/patient/{patientId} ──────────────
        [HttpGet("allocations/patient/{patientId}")]
        [Authorize(Roles = "Admin,Doctor,Receptionist,Nurse,Patient,User")]
        public async Task<IActionResult> GetAllocationsByPatient(int patientId)
        {
            var allocations = await _wardRepo.GetAllocationsByPatientAsync(patientId);
            return Ok(allocations);
        }

        // ── POST /api/ward/allocations ──────────────────────────────────
        [HttpPost("allocations")]
        [Authorize(Roles = "Admin,Doctor,Receptionist")]
        public async Task<IActionResult> CreateAllocation([FromBody] CreateAllocationDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            var currentUserId = GetCurrentUserId();
            if (!currentUserId.HasValue)
                return Unauthorized(new { Message = "User authentication required." });

            // Check bed availability
            var bed = await _wardRepo.GetBedByIdAsync(dto.BedId);
            if (bed == null)
                return NotFound(new { Message = "Bed not found." });

            if (bed.Status != BedStatus.Available)
                return BadRequest(new { Message = $"Bed is currently {bed.Status}." });

            // Check if patient already has active allocation
            var existingAllocation = await _wardRepo.GetAllocationsByPatientAsync(dto.PatientId);
            if (existingAllocation.Any(a => a.Status == BedAllocationStatus.Active))
                return BadRequest(new { Message = "Patient already has an active bed allocation." });

            var dailyRate = HospitalBillingHelper.ResolveDailyRate(bed.DailyChargeAmount, bed.Room?.DailyChargeAmount);
            var admissionDate = DateTime.Now;
            var estimatedEnd = (dto.ExpectedDischargeDate.HasValue && dto.ExpectedDischargeDate.Value.Date > admissionDate.Date)
                ? dto.ExpectedDischargeDate.Value
                : admissionDate;
            var estimatedDays = HospitalBillingHelper.CalculateStayDays(admissionDate, estimatedEnd);
            var estimatedCharge = dailyRate * estimatedDays;

            var allocation = new BedAllocation
            {
                BedId = dto.BedId,
                PatientId = dto.PatientId,
                AdmittedByDoctorId = dto.AdmittedByDoctorId,
                AdmissionDate = admissionDate,
                ExpectedDischargeDate = dto.ExpectedDischargeDate,
                AdmissionReason = dto.AdmissionReason,
                Status = BedAllocationStatus.Active,
                ParentAllocationId = null,
                DailyRate = dailyRate > 0 ? dailyRate : null,
                IsPaid = false
            };

            // Update bed status
            bed.Status = BedStatus.Occupied;
            _wardRepo.UpdateBed(bed);

            await _wardRepo.AddAllocationAsync(allocation);
            await _wardRepo.SaveChangesAsync();

            await _auditLogRepo.LogAsync(currentUserId, "Admit", "BedAllocation", allocation.AllocationId.ToString(),
                newValues: $"Bed:{dto.BedId}, Patient:{dto.PatientId}, DailyRate:{dailyRate:0.00}",
                ipAddress: GetClientIp());
            await _auditLogRepo.SaveChangesAsync();

            return Ok(new
            {
                allocation.AllocationId,
                DailyRate = dailyRate,
                EstimatedDays = estimatedDays,
                EstimatedCharge = estimatedCharge,
                Message = dailyRate > 0
                    ? $"Patient admitted to Bed {bed.BedNumber} (৳{dailyRate:0.00}/day). Stay charges will be included as line items during billing."
                    : $"Patient admitted to Bed {bed.BedNumber} successfully."
            });
        }

        // ── GET /api/ward/allocations/{id}/discharge-check ──────────────
        [HttpGet("allocations/{id}/discharge-check")]
        [Authorize(Roles = "Admin,Doctor,Receptionist,Nurse")]
        public async Task<IActionResult> CheckDischargeEligibility(int id)
        {
            var currentUserId = GetCurrentUserId();
            if (!currentUserId.HasValue)
                return Unauthorized(new { Message = "User authentication required." });

            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            var allocInfo = await connection.QueryFirstOrDefaultAsync<(int AllocationId, int PatientId, string Status)>(
                "SELECT AllocationId, PatientId, Status FROM BedAllocations WHERE AllocationId = @Id",
                new { Id = id });
            if (allocInfo.AllocationId == 0)
                return NotFound(new { Message = "Allocation not found." });

            var now = DateTime.Now;
            var segments = await _billingHelper.GetAdmissionSegmentsAsync(
                connection,
                allocInfo.PatientId,
                tx: null,
                chainAllocationId: id,
                activeAsOfDate: now,
                useExpectedDateIfFuture: false);

            var dues = await _billingHelper.GetPatientOutstandingDuesAsync(
                connection,
                allocInfo.PatientId,
                tx: null,
                activeAdmissionAsOf: now,
                useExpectedDateIfFuture: false);

            var activeSegment = segments.FirstOrDefault(s => s.AllocationId == id) ?? segments.LastOrDefault();
            var totalDays = segments.Sum(s => s.TotalDays);
            var totalAdmissionCharge = segments.Sum(s => s.TotalCharge);
            var paidAdmissionCharge = segments.Sum(s => s.PaidAmount);
            var unpaidAdmissionCharge = segments.Sum(s => Math.Max(0m, s.TotalCharge - s.PaidAmount));

            return Ok(new
            {
                AllocationId = id,
                allocInfo.PatientId,
                allocInfo.Status,
                TotalDays = totalDays,
                DailyRate = activeSegment?.DailyRate ?? 0m,
                TotalAdmissionCharge = totalAdmissionCharge,
                PaidAdmissionCharge = paidAdmissionCharge,
                UnpaidAdmissionCharge = unpaidAdmissionCharge,
                BillId = (int?)null,
                BillCode = activeSegment?.BillCode,
                CanDischarge = dues.TotalRemainingBalance <= 0m,
                dues.UnpaidBillDue,
                dues.UnbilledChargesDue,
                dues.TotalRemainingBalance,
                dues.UnpaidBillCodes,
                dues.UnbilledChargeDescriptions,
                Segments = segments
            });
        }

        // ── PUT /api/ward/allocations/{id}/discharge ────────────────────
        [HttpPut("allocations/{id}/discharge")]
        [Authorize(Roles = "Admin,Doctor")]
        public async Task<IActionResult> DischargePatient(int id, [FromBody] DischargeDto? dto)
        {
            var allocation = await _wardRepo.GetAllocationByIdAsync(id);
            if (allocation == null)
                return NotFound(new { Message = "Allocation not found." });

            if (allocation.Status != BedAllocationStatus.Active)
                return BadRequest(new { Message = "Allocation is not active." });

            var currentUserId = GetCurrentUserId();
            if (!currentUserId.HasValue)
                return Unauthorized(new { Message = "User authentication required." });

            var now = DateTime.Now;
            PatientOutstandingDuesResult dues;
            List<AdmissionSegmentDto> segments;

            using (var connection = new SqlConnection(_connectionString))
            {
                await connection.OpenAsync();
                segments = await _billingHelper.GetAdmissionSegmentsAsync(
                    connection,
                    allocation.PatientId,
                    tx: null,
                    chainAllocationId: id,
                    activeAsOfDate: now,
                    useExpectedDateIfFuture: false);

                dues = await _billingHelper.GetPatientOutstandingDuesAsync(
                    connection,
                    allocation.PatientId,
                    tx: null,
                    activeAdmissionAsOf: now,
                    useExpectedDateIfFuture: false);
            }

            if (dues.TotalRemainingBalance > 0)
            {
                bool requestedOverride = dto?.OverridePendingDues == true;
                if (!requestedOverride)
                {
                    var billListText = dues.UnpaidBillCodes.Any()
                        ? $" (Unpaid Bills: {string.Join(", ", dues.UnpaidBillCodes)})"
                        : string.Empty;

                    return BadRequest(new
                    {
                        Message = $"Cannot discharge patient. Outstanding balance of ৳{dues.TotalRemainingBalance:0.00} must be settled before discharge{billListText}.",
                        Code = "OUTSTANDING_DUES",
                        RemainingBalance = dues.TotalRemainingBalance,
                        UnpaidBillDue = dues.UnpaidBillDue,
                        UnbilledChargesDue = dues.UnbilledChargesDue,
                        UnpaidBillCodes = dues.UnpaidBillCodes,
                        UnbilledChargeDescriptions = dues.UnbilledChargeDescriptions,
                        Segments = segments
                    });
                }

                if (!User.IsInRole("Admin"))
                {
                    return StatusCode(StatusCodes.Status403Forbidden, new
                    {
                        Message = "Only an Administrator can authorize discharge with an outstanding balance.",
                        Code = "OVERRIDE_FORBIDDEN"
                    });
                }

                if (string.IsNullOrWhiteSpace(dto?.OverrideReason))
                {
                    return BadRequest(new
                    {
                        Message = "An authorized settlement/override reason is required to discharge with an outstanding balance.",
                        Code = "OVERRIDE_REASON_REQUIRED"
                    });
                }
            }

            allocation.Status = BedAllocationStatus.Discharged;
            allocation.ActualDischargeDate = now;
            if (!allocation.DailyRate.HasValue || allocation.DailyRate <= 0m)
            {
                var curSegment = segments.FirstOrDefault(s => s.AllocationId == id);
                if (curSegment != null && curSegment.DailyRate > 0m)
                    allocation.DailyRate = curSegment.DailyRate;
            }

            var noteParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(dto?.DischargeReason))
                noteParts.Add(dto!.DischargeReason.Trim());
            if (dues.TotalRemainingBalance > 0 && dto?.OverridePendingDues == true)
            {
                var actor = User.FindFirstValue(ClaimTypes.Name) ?? $"User#{currentUserId}";
                noteParts.Add($"[Authorized Settlement Override by {actor}: {dto.OverrideReason!.Trim()} | Remaining Balance: ৳{dues.TotalRemainingBalance:0.00}]");
            }
            if (noteParts.Any())
            {
                var combinedNotes = string.Join(" | ", noteParts);
                allocation.DischargeNotes = combinedNotes.Length > 500 ? combinedNotes[..500] : combinedNotes;
            }
            _wardRepo.UpdateAllocation(allocation);

            // Release the bed
            var bed = await _wardRepo.GetBedByIdAsync(allocation.BedId);
            if (bed != null)
            {
                bed.Status = BedStatus.Available;
                _wardRepo.UpdateBed(bed);
            }

            await _wardRepo.SaveChangesAsync();

            var totalDays = segments.Sum(s => s.TotalDays);
            var totalAdmissionCharge = segments.Sum(s => s.TotalCharge);
            var auditAction = (dues.TotalRemainingBalance > 0 && dto?.OverridePendingDues == true)
                ? "DischargeOverride"
                : "Discharge";
            await _auditLogRepo.LogAsync(
                currentUserId,
                auditAction,
                "BedAllocation",
                id.ToString(),
                oldValues: dues.TotalRemainingBalance > 0 ? $"OutstandingDue:{dues.TotalRemainingBalance:0.00}" : null,
                newValues: dto?.OverridePendingDues == true ? dto.OverrideReason : $"Days:{totalDays}, Charge:{totalAdmissionCharge:0.00}",
                ipAddress: GetClientIp());
            await _auditLogRepo.SaveChangesAsync();

            return Ok(new
            {
                Message = dues.TotalRemainingBalance > 0
                    ? "Patient discharged with recorded administrative settlement override and bed released."
                    : "Patient discharged successfully and bed released.",
                TotalDays = totalDays,
                TotalAdmissionCharge = totalAdmissionCharge
            });
        }

        // ── PUT /api/ward/allocations/{id}/transfer ─────────────────────
        [HttpPut("allocations/{id}/transfer")]
        [Authorize(Roles = "Admin,Doctor,Receptionist,Nurse")]
        public async Task<IActionResult> TransferPatient(int id, [FromBody] TransferDto dto)
        {
            var allocation = await _wardRepo.GetAllocationByIdAsync(id);
            if (allocation == null)
                return NotFound(new { Message = "Allocation not found." });

            if (allocation.Status != BedAllocationStatus.Active)
                return BadRequest(new { Message = "Allocation is not active." });

            if (allocation.BedId == dto.NewBedId)
                return BadRequest(new { Message = "Patient is already occupying this bed." });

            var newBed = await _wardRepo.GetBedByIdAsync(dto.NewBedId);
            if (newBed == null)
                return NotFound(new { Message = "New bed not found." });

            if (newBed.Status != BedStatus.Available)
                return BadRequest(new { Message = $"New bed is currently {newBed.Status}." });

            var currentUserId = GetCurrentUserId();
            if (!currentUserId.HasValue)
                return Unauthorized(new { Message = "User authentication required." });

            var transferTime = DateTime.Now;
            var oldBed = await _wardRepo.GetBedByIdAsync(allocation.BedId);

            if (!allocation.DailyRate.HasValue || allocation.DailyRate <= 0m)
            {
                allocation.DailyRate = HospitalBillingHelper.ResolveDailyRate(
                    oldBed?.DailyChargeAmount,
                    oldBed?.Room?.DailyChargeAmount);
            }

            // Close old stay segment as Transferred (patient remains admitted in the new bed segment)
            allocation.Status = BedAllocationStatus.Transferred;
            allocation.ActualDischargeDate = transferTime;
            _wardRepo.UpdateAllocation(allocation);

            // Free old bed
            if (oldBed != null)
            {
                oldBed.Status = BedStatus.Available;
                _wardRepo.UpdateBed(oldBed);
            }

            // Create new active stay segment linked via ParentAllocationId
            var newDailyRate = HospitalBillingHelper.ResolveDailyRate(newBed.DailyChargeAmount, newBed.Room?.DailyChargeAmount);
            var newAllocation = new BedAllocation
            {
                BedId = dto.NewBedId,
                PatientId = allocation.PatientId,
                AdmittedByDoctorId = allocation.AdmittedByDoctorId,
                AdmissionDate = transferTime,
                ExpectedDischargeDate = dto.ExpectedDischargeDate ?? allocation.ExpectedDischargeDate,
                AdmissionReason = !string.IsNullOrWhiteSpace(dto.TransferReason) ? dto.TransferReason : allocation.AdmissionReason,
                Status = BedAllocationStatus.Active,
                ParentAllocationId = allocation.AllocationId,
                DailyRate = newDailyRate > 0 ? newDailyRate : null,
                IsPaid = false
            };

            newBed.Status = BedStatus.Occupied;
            _wardRepo.UpdateBed(newBed);

            await _wardRepo.AddAllocationAsync(newAllocation);
            await _wardRepo.SaveChangesAsync();

            var oldSegmentDays = HospitalBillingHelper.CalculateStayDays(allocation.AdmissionDate, transferTime);
            var oldSegmentCharge = (allocation.DailyRate ?? 0m) * oldSegmentDays;

            await _auditLogRepo.LogAsync(
                currentUserId,
                "Transfer",
                "BedAllocation",
                newAllocation.AllocationId.ToString(),
                oldValues: $"FromAllocation:{allocation.AllocationId}, Bed:{allocation.BedId}, SegmentDays:{oldSegmentDays}, Charge:{oldSegmentCharge:0.00}",
                newValues: $"ToBed:{dto.NewBedId}, DailyRate:{newDailyRate:0.00}, Reason:{dto.TransferReason}",
                ipAddress: GetClientIp());
            await _auditLogRepo.SaveChangesAsync();

            return Ok(new
            {
                newAllocation.AllocationId,
                PreviousAllocationId = allocation.AllocationId,
                PreviousSegmentDays = oldSegmentDays,
                PreviousSegmentCharge = oldSegmentCharge,
                NewDailyRate = newDailyRate,
                Message = $"Patient transferred to Bed {newBed.BedNumber} (৳{newDailyRate:0.00}/day). Stay segments will aggregate cleanly during billing."
            });
        }

        // ── Helpers ─────────────────────────────────────────────────────
        private int? GetCurrentUserId()
        {
            var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return claim != null ? int.Parse(claim) : null;
        }

        private string? GetClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString();
    }

    
  
}
