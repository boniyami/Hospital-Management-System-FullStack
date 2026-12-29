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
    public class PharmacyController : ControllerBase
    {
        private readonly IPharmacyRepository _pharmacyRepo;
        private readonly IAuditLogRepository _auditLogRepo;
        private readonly HospitalBillingHelper _billingHelper;
        private readonly string _connectionString;

        public PharmacyController(
            IPharmacyRepository pharmacyRepo,
            IAuditLogRepository auditLogRepo,
            HospitalBillingHelper billingHelper,
            IConfiguration configuration)
        {
            _pharmacyRepo = pharmacyRepo;
            _auditLogRepo = auditLogRepo;
            _billingHelper = billingHelper;
            _connectionString = configuration.GetConnectionString("con")!;
        }

        // ═════════════════════════════════════════════════════════════════
        //  CATEGORIES
        // ═════════════════════════════════════════════════════════════════

        // ── GET /api/pharmacy/categories ─────────────────────────────────
        [HttpGet("categories")]
        [AllowAnonymous]
        public async Task<IActionResult> GetAllCategories()
        {
            var categories = await _pharmacyRepo.GetAllCategoriesAsync();
            return Ok(categories);
        }

        // ── GET /api/pharmacy/categories/{id} ───────────────────────────
        [HttpGet("categories/{id}")]
        [AllowAnonymous]
        public async Task<IActionResult> GetCategoryById(int id)
        {
            var category = await _pharmacyRepo.GetCategoryByIdAsync(id);
            if (category == null)
                return NotFound(new { Message = "Category not found." });
            return Ok(category);
        }

        // ── POST /api/pharmacy/categories ───────────────────────────────
        [HttpPost("categories")]
        [Authorize(Roles = "Admin,Pharmacist")]
        public async Task<IActionResult> CreateCategory([FromBody] CreateCategoryDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            var existing = await _pharmacyRepo.GetCategoryByNameAsync(dto.CategoryName);
            if (existing != null)
                return BadRequest(new { Message = "Category name already exists." });

            var category = new MedicineCategory
            {
                CategoryName = dto.CategoryName,
                Description = dto.Description
            };

            await _pharmacyRepo.AddCategoryAsync(category);
            await _pharmacyRepo.SaveChangesAsync();

            return CreatedAtAction(nameof(GetCategoryById), new { id = category.CategoryId },
                new { category.CategoryId, Message = "Category created successfully." });
        }

        // ── PUT /api/pharmacy/categories/{id} ───────────────────────────
        [HttpPut("categories/{id}")]
        [Authorize(Roles = "Admin,Pharmacist")]
        public async Task<IActionResult> UpdateCategory(int id, [FromBody] CreateCategoryDto dto)
        {
            var category = await _pharmacyRepo.GetCategoryByIdAsync(id);
            if (category == null)
                return NotFound(new { Message = "Category not found." });

            category.CategoryName = dto.CategoryName;
            category.Description = dto.Description;
            _pharmacyRepo.UpdateCategory(category);
            await _pharmacyRepo.SaveChangesAsync();

            return Ok(new { Message = "Category updated successfully." });
        }

        // ── DELETE /api/pharmacy/categories/{id} ────────────────────────
        [HttpDelete("categories/{id}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DeleteCategory(int id)
        {
            var category = await _pharmacyRepo.GetCategoryByIdAsync(id);
            if (category == null)
                return NotFound(new { Message = "Category not found." });

            if (category.Medicines.Any())
                return BadRequest(new { Message = "Cannot delete category with existing medicines." });

            _pharmacyRepo.RemoveCategory(category);
            await _pharmacyRepo.SaveChangesAsync();

            return Ok(new { Message = "Category deleted successfully." });
        }

        // ═════════════════════════════════════════════════════════════════
        //  MEDICINES
        // ═════════════════════════════════════════════════════════════════

        // ── GET /api/pharmacy/medicines ──────────────────────────────────
        [HttpGet("medicines")]
        [AllowAnonymous]
        public async Task<IActionResult> GetAllMedicines()
        {
            using var connection = new SqlConnection(_connectionString);
            var medicines = await connection.QueryAsync(
                "sp_GetAllMedicines",
                commandType: CommandType.StoredProcedure);
            return Ok(medicines);
        }

        // ── GET /api/pharmacy/medicines/{id} ────────────────────────────
        [HttpGet("medicines/{id}")]
        [AllowAnonymous]
        public async Task<IActionResult> GetMedicineById(int id)
        {
            var medicine = await _pharmacyRepo.GetMedicineWithStockAsync(id);
            if (medicine == null)
                return NotFound(new { Message = "Medicine not found." });
            return Ok(medicine);
        }

        // ── GET /api/pharmacy/medicines/search?term=xxx ─────────────────
        [HttpGet("medicines/search")]
        [AllowAnonymous]
        public async Task<IActionResult> SearchMedicines([FromQuery] string term)
        {
            if (string.IsNullOrWhiteSpace(term))
                return BadRequest(new { Message = "Search term is required." });

            using var connection = new SqlConnection(_connectionString);
            var medicines = await connection.QueryAsync(
                "sp_SearchMedicines",
                new { SearchTerm = term },
                commandType: CommandType.StoredProcedure);
            return Ok(medicines);
        }

        // ── GET /api/pharmacy/medicines/category/{categoryId} ───────────
        [HttpGet("medicines/category/{categoryId}")]
        [AllowAnonymous]
        public async Task<IActionResult> GetMedicinesByCategory(int categoryId)
        {
            var medicines = await _pharmacyRepo.GetByCategoryAsync(categoryId);
            return Ok(medicines);
        }

        // ── POST /api/pharmacy/medicines ────────────────────────────────
        [HttpPost("medicines")]
        [Authorize(Roles = "Admin,Pharmacist")]
        public async Task<IActionResult> CreateMedicine([FromBody] CreateMedicineDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            var medicine = new Medicine
            {
                MedicineName = dto.MedicineName,
                GenericName = dto.GenericName,
                BrandName = dto.BrandName,
                Manufacturer = dto.Manufacturer,
                CategoryId = dto.CategoryId,
                Strength = dto.Strength,
                Form = dto.Form,
                UnitPrice = dto.UnitPrice,
                UnitsPerStrip = dto.UnitsPerStrip,
                RequiresPrescription = dto.RequiresPrescription,
                DrugRegistrationNumber = dto.DrugRegistrationNumber
            };

            await _pharmacyRepo.AddAsync(medicine);
            await _pharmacyRepo.SaveChangesAsync();

            var userId = GetCurrentUserId();
            await _auditLogRepo.LogAsync(userId, "Create", "Medicine", medicine.MedicineId.ToString(),
                ipAddress: GetClientIp());
            await _auditLogRepo.SaveChangesAsync();

            return CreatedAtAction(nameof(GetMedicineById), new { id = medicine.MedicineId },
                new { medicine.MedicineId, Message = "Medicine created successfully." });
        }

        // ── PUT /api/pharmacy/medicines/{id} ────────────────────────────
        [HttpPut("medicines/{id}")]
        [Authorize(Roles = "Admin,Pharmacist")]
        public async Task<IActionResult> UpdateMedicine(int id, [FromBody] UpdateMedicineDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            var medicine = await _pharmacyRepo.GetByIdAsync(id);
            if (medicine == null)
                return NotFound(new { Message = "Medicine not found." });

            medicine.MedicineName = dto.MedicineName;
            medicine.GenericName = dto.GenericName;
            medicine.BrandName = dto.BrandName;
            medicine.Manufacturer = dto.Manufacturer;
            medicine.CategoryId = dto.CategoryId;
            medicine.Strength = dto.Strength;
            medicine.Form = dto.Form;
            medicine.UnitPrice = dto.UnitPrice;
            medicine.UnitsPerStrip = dto.UnitsPerStrip;
            medicine.RequiresPrescription = dto.RequiresPrescription;
            medicine.IsActive = dto.IsActive;

            _pharmacyRepo.Update(medicine);
            await _pharmacyRepo.SaveChangesAsync();

            return Ok(new { Message = "Medicine updated successfully." });
        }

        // ── DELETE /api/pharmacy/medicines/{id} ─────────────────────────
        [HttpDelete("medicines/{id}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DeleteMedicine(int id)
        {
            var medicine = await _pharmacyRepo.GetByIdAsync(id);
            if (medicine == null)
                return NotFound(new { Message = "Medicine not found." });

            medicine.IsDeleted = true;
            medicine.DeletedAt = DateTime.Now;
            medicine.IsActive = false;
            _pharmacyRepo.Update(medicine);
            await _pharmacyRepo.SaveChangesAsync();

            return Ok(new { Message = "Medicine deleted successfully." });
        }

        // ═════════════════════════════════════════════════════════════════
        //  STOCK
        // ═════════════════════════════════════════════════════════════════

        // ── GET /api/pharmacy/stock/{medicineId} ────────────────────────
        [HttpGet("stock/{medicineId}")]
        [Authorize(Roles = "Admin,Pharmacist")]
        public async Task<IActionResult> GetStockByMedicine(int medicineId)
        {
            var stock = await _pharmacyRepo.GetStockByMedicineAsync(medicineId);
            return Ok(stock);
        }

        // ── GET /api/pharmacy/stock/low ─────────────────────────────────
        [HttpGet("stock/low")]
        [Authorize(Roles = "Admin,Pharmacist")]
        public async Task<IActionResult> GetLowStock()
        {
            using var connection = new SqlConnection(_connectionString);
            var stock = await connection.QueryAsync(
                "sp_GetLowStockItems",
                commandType: CommandType.StoredProcedure);
            return Ok(stock);
        }

        // ── GET /api/pharmacy/stock/expiring?beforeDate=xxx ─────────────
        [HttpGet("stock/expiring")]
        [Authorize(Roles = "Admin,Pharmacist")]
        public async Task<IActionResult> GetExpiringStock([FromQuery] DateTime? beforeDate)
        {
            var date = beforeDate ?? DateTime.Today.AddMonths(3);
            using var connection = new SqlConnection(_connectionString);
            var stock = await connection.QueryAsync(
                "sp_GetExpiringStock",
                new { BeforeDate = date },
                commandType: CommandType.StoredProcedure);
            return Ok(stock);
        }

        // ── POST /api/pharmacy/stock ────────────────────────────────────
        [HttpPost("stock")]
        [Authorize(Roles = "Admin,Pharmacist")]
        public async Task<IActionResult> AddStock([FromBody] CreateStockDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            if (dto.QuantityInStock <= 0)
                return BadRequest(new { Message = "Stock quantity must be greater than zero." });

            var medicine = await _pharmacyRepo.GetByIdAsync(dto.MedicineId);
            if (medicine == null)
                return NotFound(new { Message = "Medicine not found." });

            var userId = GetCurrentUserId();
            var existingBatches = await _pharmacyRepo.GetStockByMedicineAsync(dto.MedicineId);
            var existingBatch = existingBatches.FirstOrDefault(s =>
                string.Equals(s.BatchNumber, dto.BatchNumber.Trim(), StringComparison.OrdinalIgnoreCase));

            if (existingBatch != null)
            {
                int oldQty = existingBatch.QuantityInStock;
                existingBatch.QuantityInStock += dto.QuantityInStock;
                existingBatch.ExpiryDate = dto.ExpiryDate;
                if (dto.PurchasePrice.HasValue)
                    existingBatch.PurchasePrice = dto.PurchasePrice;
                if (!string.IsNullOrWhiteSpace(dto.SupplierName))
                    existingBatch.SupplierName = dto.SupplierName;
                existingBatch.ReorderLevel = dto.ReorderLevel > 0 ? dto.ReorderLevel : existingBatch.ReorderLevel;

                _pharmacyRepo.UpdateStock(existingBatch);
                await _pharmacyRepo.SaveChangesAsync();

                await _auditLogRepo.LogAsync(userId, "Restock", "MedicineStock", existingBatch.StockId.ToString(),
                    oldValues: $"Qty:{oldQty}", newValues: $"Qty:{existingBatch.QuantityInStock} (+{dto.QuantityInStock})",
                    ipAddress: GetClientIp());
                await _auditLogRepo.SaveChangesAsync();

                return Ok(new { existingBatch.StockId, existingBatch.QuantityInStock, Message = "Existing batch restocked successfully." });
            }

            var stock = new MedicineStock
            {
                MedicineId = dto.MedicineId,
                BatchNumber = dto.BatchNumber.Trim(),
                QuantityInStock = dto.QuantityInStock,
                PurchasePrice = dto.PurchasePrice,
                ExpiryDate = dto.ExpiryDate,
                ManufactureDate = dto.ManufactureDate,
                SupplierName = dto.SupplierName,
                ReceivedDate = DateTime.Now,
                ReorderLevel = dto.ReorderLevel > 0 ? dto.ReorderLevel : 10
            };

            await _pharmacyRepo.AddStockAsync(stock);
            await _pharmacyRepo.SaveChangesAsync();

            await _auditLogRepo.LogAsync(userId, "AddStock", "MedicineStock", stock.StockId.ToString(),
                newValues: $"MedicineId:{dto.MedicineId}, Batch:{stock.BatchNumber}, Qty:{dto.QuantityInStock}",
                ipAddress: GetClientIp());
            await _auditLogRepo.SaveChangesAsync();

            return Ok(new { stock.StockId, stock.QuantityInStock, Message = "Stock added successfully." });
        }

        // ── PUT /api/pharmacy/stock/{stockId} ───────────────────────────
        [HttpPut("stock/{stockId}")]
        [Authorize(Roles = "Admin,Pharmacist")]
        public async Task<IActionResult> UpdateStock(int stockId, [FromBody] UpdateStockDto dto)
        {
            if (dto.QuantityInStock < 0)
                return BadRequest(new { Message = "Stock quantity cannot be negative." });

            using var connection = new SqlConnection(_connectionString);
            var existing = await connection.QueryFirstOrDefaultAsync<MedicineStock>(
                "SELECT * FROM MedicineStocks WHERE StockId = @StockId",
                new { StockId = stockId });

            if (existing == null)
                return NotFound(new { Message = "Stock batch not found." });

            int oldQty = existing.QuantityInStock;
            await connection.ExecuteAsync(
                @"UPDATE MedicineStocks
                  SET QuantityInStock = @QuantityInStock,
                      ReorderLevel = @ReorderLevel
                  WHERE StockId = @StockId",
                new { StockId = stockId, dto.QuantityInStock, dto.ReorderLevel });

            var userId = GetCurrentUserId();
            await _auditLogRepo.LogAsync(userId, "AdjustStock", "MedicineStock", stockId.ToString(),
                oldValues: $"Qty:{oldQty}", newValues: $"Qty:{dto.QuantityInStock}, Reorder:{dto.ReorderLevel}",
                ipAddress: GetClientIp());
            await _auditLogRepo.SaveChangesAsync();

            return Ok(new { Message = "Stock updated successfully." });
        }

        // ═════════════════════════════════════════════════════════════════
        //  PHARMACY ORDERS
        // ═════════════════════════════════════════════════════════════════

        // ── GET /api/pharmacy/orders ────────────────────────────────────
        [HttpGet("orders")]
        [Authorize(Roles = "Admin,Pharmacist")]
        public async Task<IActionResult> GetAllOrders()
        {
            using var connection = new SqlConnection(_connectionString);
            var orders = await connection.QueryAsync(
                @"SELECT po.PharmacyOrderId, po.OrderCode, po.PatientId,
                         p.FirstName + ' ' + p.LastName AS PatientName, p.PatientCode,
                         po.PrescriptionId, pr.PrescriptionCode,
                         po.OrderDate, po.TotalAmount, po.DiscountAmount, po.PaidAmount,
                         po.Status, po.ProcessedByUserId, u.UserName AS ProcessedBy, po.CreatedAt
                  FROM PharmacyOrders po
                  LEFT JOIN Patients p ON po.PatientId = p.PatientId
                  LEFT JOIN Prescriptions pr ON po.PrescriptionId = pr.PrescriptionId
                  LEFT JOIN Users u ON po.ProcessedByUserId = u.Id
                  ORDER BY po.OrderDate DESC, po.PharmacyOrderId DESC");
            return Ok(orders);
        }

        // ── GET /api/pharmacy/orders/{id} ───────────────────────────────
        [HttpGet("orders/{id}")]
        [Authorize(Roles = "Admin,Pharmacist")]
        public async Task<IActionResult> GetOrderById(int id)
        {
            using var connection = new SqlConnection(_connectionString);
            using var multi = await connection.QueryMultipleAsync(
                "sp_GetPharmacyOrderWithItems",
                new { OrderId = id },
                commandType: CommandType.StoredProcedure);

            var order = await multi.ReadFirstOrDefaultAsync();
            if (order == null)
                return NotFound(new { Message = "Pharmacy order not found." });

            var items = await multi.ReadAsync();
            return Ok(new { Order = order, Items = items });
        }

        // ── GET /api/pharmacy/orders/patient/{patientId} ────────────────
        [HttpGet("orders/patient/{patientId}")]
        [Authorize(Roles = "Admin,Pharmacist,Doctor,Patient,User")]
        public async Task<IActionResult> GetOrdersByPatient(int patientId)
        {
            var orders = await _pharmacyRepo.GetOrdersByPatientAsync(patientId);
            return Ok(orders);
        }

        // ── GET /api/pharmacy/orders/status/{status} ────────────────────
        [HttpGet("orders/status/{status}")]
        [Authorize(Roles = "Admin,Pharmacist")]
        public async Task<IActionResult> GetOrdersByStatus(PharmacyOrderStatus status)
        {
            var orders = await _pharmacyRepo.GetOrdersByStatusAsync(status);
            return Ok(orders);
        }

        // ── POST /api/pharmacy/orders ───────────────────────────────────
        [HttpPost("orders")]
        [Authorize(Roles = "Admin,Pharmacist")]
        public async Task<IActionResult> CreateOrder([FromBody] CreatePharmacyOrderDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            if (dto.Items == null || !dto.Items.Any())
                return BadRequest(new { Message = "At least one medicine item is required." });

            var purchaseDto = new PurchasePharmacyDto
            {
                PatientId = dto.PatientId,
                PrescriptionId = dto.PrescriptionId,
                OrderCode = dto.OrderCode,
                DiscountAmount = dto.DiscountAmount,
                MergeIntoExistingBill = dto.PatientId.HasValue,
                PayNowAmount = dto.PaidAmount,
                PaymentMethod = PaymentMethod.Cash,
                Items = dto.Items.Select(i => new PurchasePharmacyItemDto
                {
                    MedicineId = i.MedicineId,
                    StockId = i.StockId,
                    Quantity = i.Quantity
                }).ToList()
            };

            return await PurchaseMedicines(purchaseDto);
        }

        // ── POST /api/pharmacy/purchase ─────────────────────────────────
        [HttpPost("purchase")]
        [Authorize(Roles = "Admin,Pharmacist")]
        public async Task<IActionResult> PurchaseMedicines([FromBody] PurchasePharmacyDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            if (dto.Items == null || !dto.Items.Any())
                return BadRequest(new { Message = "Select at least one medicine to purchase." });

            if (dto.DiscountAmount < 0 || dto.PayNowAmount < 0)
                return BadRequest(new { Message = "Discount and payment amounts cannot be negative." });

            foreach (var item in dto.Items)
            {
                if (item.Quantity <= 0)
                    return BadRequest(new { Message = "Purchase quantity must be at least 1 for every medicine." });
            }

            var currentUserId = GetCurrentUserId();
            if (!currentUserId.HasValue)
                return Unauthorized(new { Message = "User authentication required." });

            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();
            using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable);

            var stockAuditLogs = new List<(string StockId, string OldVal, string NewVal)>();

            try
            {
                int? resolvedPatientId = dto.PatientId;

                if (dto.PrescriptionId.HasValue)
                {
                    var rx = await connection.QueryFirstOrDefaultAsync<(int PrescriptionId, int PatientId, bool IsDispensed)>(
                        @"SELECT PrescriptionId, PatientId, IsDispensed
                          FROM Prescriptions WITH (UPDLOCK, HOLDLOCK)
                          WHERE PrescriptionId = @PrescriptionId",
                        new { dto.PrescriptionId },
                        transaction);

                    if (rx.PrescriptionId == 0)
                    {
                        await transaction.RollbackAsync();
                        return NotFound(new { Message = "Prescription not found." });
                    }

                    if (!resolvedPatientId.HasValue)
                        resolvedPatientId = rx.PatientId;
                    else if (resolvedPatientId.Value != rx.PatientId)
                    {
                        await transaction.RollbackAsync();
                        return BadRequest(new { Message = "Selected patient does not match the prescription's patient." });
                    }
                }

                if (resolvedPatientId.HasValue)
                {
                    var patExists = await connection.ExecuteScalarAsync<int>(
                        "SELECT COUNT(1) FROM Patients WHERE PatientId = @PatientId AND IsDeleted = 0",
                        new { PatientId = resolvedPatientId.Value },
                        transaction);
                    if (patExists == 0)
                    {
                        await transaction.RollbackAsync();
                        return NotFound(new { Message = "Selected patient was not found." });
                    }
                }

                var orderCode = string.IsNullOrWhiteSpace(dto.OrderCode)
                    ? await GenerateUniqueOrderCodeAsync(connection, transaction)
                    : dto.OrderCode.Trim();

                var codeExists = await connection.ExecuteScalarAsync<int>(
                    "SELECT COUNT(1) FROM PharmacyOrders WITH (UPDLOCK, HOLDLOCK) WHERE OrderCode = @OrderCode",
                    new { OrderCode = orderCode },
                    transaction);
                if (codeExists > 0)
                    orderCode = await GenerateUniqueOrderCodeAsync(connection, transaction);

                decimal totalAmount = 0m;
                var resolvedItems = new List<(int MedicineId, string MedicineName, string? Strength, int? PrimaryStockId, int Quantity, decimal UnitPrice, decimal Subtotal)>();

                // Aggregate requested quantities per medicine so stock is validated and deducted in FEFO order
                foreach (var item in dto.Items)
                {
                    var med = await connection.QueryFirstOrDefaultAsync<(int MedicineId, string MedicineName, string? Strength, decimal UnitPrice, bool IsActive, bool IsDeleted)>(
                        @"SELECT MedicineId, MedicineName, Strength, UnitPrice, IsActive, IsDeleted
                          FROM Medicines
                          WHERE MedicineId = @MedicineId",
                        new { item.MedicineId },
                        transaction);

                    if (med.MedicineId == 0 || med.IsDeleted || !med.IsActive)
                    {
                        await transaction.RollbackAsync();
                        return BadRequest(new { Message = $"Medicine #{item.MedicineId} was not found or is inactive." });
                    }

                    // Lock available batches in FEFO order (specific StockId first if requested)
                    var batches = (await connection.QueryAsync<(int StockId, string BatchNumber, int QuantityInStock, DateTime ExpiryDate)>(
                        @"SELECT StockId, BatchNumber, QuantityInStock, ExpiryDate
                          FROM MedicineStocks WITH (UPDLOCK, HOLDLOCK)
                          WHERE MedicineId = @MedicineId AND QuantityInStock > 0
                          ORDER BY CASE WHEN @PreferredStockId IS NOT NULL AND StockId = @PreferredStockId THEN 0 ELSE 1 END,
                                   ExpiryDate ASC, StockId ASC",
                        new { item.MedicineId, PreferredStockId = item.StockId },
                        transaction)).ToList();

                    int availableQty = batches.Sum(b => b.QuantityInStock);
                    if (availableQty < item.Quantity)
                    {
                        await transaction.RollbackAsync();
                        return BadRequest(new
                        {
                            Message = $"Insufficient stock for {med.MedicineName}. Available: {availableQty}, Requested: {item.Quantity}.",
                            Code = "INSUFFICIENT_STOCK"
                        });
                    }

                    int remainingToDeduct = item.Quantity;
                    int? primaryStockId = null;

                    foreach (var batch in batches)
                    {
                        if (remainingToDeduct <= 0) break;
                        int take = Math.Min(remainingToDeduct, batch.QuantityInStock);
                        if (!primaryStockId.HasValue)
                            primaryStockId = batch.StockId;

                        int newQty = batch.QuantityInStock - take;
                        await connection.ExecuteAsync(
                            "UPDATE MedicineStocks SET QuantityInStock = @NewQty WHERE StockId = @StockId",
                            new { NewQty = newQty, batch.StockId },
                            transaction);

                        stockAuditLogs.Add((
                            batch.StockId.ToString(),
                            $"Med:{med.MedicineName}, Batch:{batch.BatchNumber}, Qty:{batch.QuantityInStock}",
                            $"Qty:{newQty} (-{take}, Order:{orderCode})"));

                        remainingToDeduct -= take;
                    }

                    decimal subtotal = item.Quantity * med.UnitPrice;
                    totalAmount += subtotal;
                    resolvedItems.Add((med.MedicineId, med.MedicineName, med.Strength, primaryStockId, item.Quantity, med.UnitPrice, subtotal));
                }

                if (dto.DiscountAmount > totalAmount)
                {
                    await transaction.RollbackAsync();
                    return BadRequest(new { Message = $"Discount amount (৳{dto.DiscountAmount:0.00}) cannot exceed order total (৳{totalAmount:0.00})." });
                }

                decimal netOrderAmount = totalAmount - dto.DiscountAmount;
                if (dto.PayNowAmount > netOrderAmount)
                {
                    await transaction.RollbackAsync();
                    return BadRequest(new { Message = $"Payment amount (৳{dto.PayNowAmount:0.00}) cannot exceed net pharmacy total (৳{netOrderAmount:0.00})." });
                }

                var now = DateTime.Now;
                bool isOrderPaid = dto.PayNowAmount >= netOrderAmount;
                DateTime? orderPaidAt = isOrderPaid ? now : null;

                var orderId = await connection.ExecuteScalarAsync<int>(
                    @"INSERT INTO PharmacyOrders (
                          OrderCode, PatientId, PrescriptionId, OrderDate,
                          TotalAmount, DiscountAmount, PaidAmount, IsPaid, PaidAt,
                          Status, ProcessedByUserId, CreatedAt
                      )
                      VALUES (
                          @OrderCode, @PatientId, @PrescriptionId, @OrderDate,
                          @TotalAmount, @DiscountAmount, @PaidAmount, @IsPaid, @PaidAt,
                          @Status, @ProcessedByUserId, @CreatedAt
                      );
                      SELECT CAST(SCOPE_IDENTITY() AS INT);",
                    new
                    {
                        OrderCode = orderCode,
                        PatientId = resolvedPatientId,
                        dto.PrescriptionId,
                        OrderDate = now,
                        TotalAmount = totalAmount,
                        dto.DiscountAmount,
                        PaidAmount = dto.PayNowAmount,
                        IsPaid = isOrderPaid,
                        PaidAt = orderPaidAt,
                        Status = PharmacyOrderStatus.Delivered.ToString(),
                        ProcessedByUserId = currentUserId.Value,
                        CreatedAt = now
                    },
                    transaction);

                // Allocate discount & immediate settlement cleanly per line item (no standalone Bill created)
                decimal remainingDiscount = dto.DiscountAmount;
                decimal remainingPayNow = dto.PayNowAmount;
                var insertedItems = new List<object>();

                for (int idx = 0; idx < resolvedItems.Count; idx++)
                {
                    var ri = resolvedItems[idx];
                    bool isLast = idx == resolvedItems.Count - 1;

                    decimal itemDiscount = 0m;
                    if (remainingDiscount > 0m && totalAmount > 0m)
                    {
                        itemDiscount = isLast
                            ? Math.Min(ri.Subtotal, remainingDiscount)
                            : Math.Min(ri.Subtotal, Math.Round(dto.DiscountAmount * (ri.Subtotal / totalAmount), 2, MidpointRounding.AwayFromZero));
                        remainingDiscount = Math.Max(0m, remainingDiscount - itemDiscount);
                    }

                    decimal itemNet = Math.Max(0m, ri.Subtotal - itemDiscount);
                    decimal itemPaid = 0m;
                    if (remainingPayNow > 0m && itemNet > 0m)
                    {
                        itemPaid = Math.Min(itemNet, remainingPayNow);
                        remainingPayNow = Math.Max(0m, remainingPayNow - itemPaid);
                    }

                    bool itemIsPaid = itemNet <= 0m || itemPaid >= itemNet;
                    DateTime? itemPaidAt = (itemIsPaid || itemPaid > 0m) ? now : null;

                    var orderItemId = await connection.ExecuteScalarAsync<int>(
                        @"INSERT INTO PharmacyOrderItems (
                              PharmacyOrderId, MedicineId, StockId, Quantity, UnitPrice, Subtotal,
                              DiscountAmount, PaidAmount, IsPaid, PaidAt, BillItemId
                          )
                          VALUES (
                              @PharmacyOrderId, @MedicineId, @StockId, @Quantity, @UnitPrice, @Subtotal,
                              @DiscountAmount, @PaidAmount, @IsPaid, @PaidAt, NULL
                          );
                          SELECT CAST(SCOPE_IDENTITY() AS INT);",
                        new
                        {
                            PharmacyOrderId = orderId,
                            ri.MedicineId,
                            StockId = ri.PrimaryStockId,
                            ri.Quantity,
                            ri.UnitPrice,
                            ri.Subtotal,
                            DiscountAmount = itemDiscount,
                            PaidAmount = itemPaid,
                            IsPaid = itemIsPaid,
                            PaidAt = itemPaidAt
                        },
                        transaction);

                    insertedItems.Add(new
                    {
                        OrderItemId = orderItemId,
                        ri.MedicineId,
                        ri.MedicineName,
                        ri.Strength,
                        ri.Quantity,
                        ri.UnitPrice,
                        ri.Subtotal,
                        DiscountAmount = itemDiscount,
                        PaidAmount = itemPaid,
                        DueAmount = Math.Max(0m, itemNet - itemPaid),
                        IsPaid = itemIsPaid
                    });
                }

                if (dto.PrescriptionId.HasValue)
                {
                    await connection.ExecuteAsync(
                        "UPDATE Prescriptions SET IsDispensed = 1 WHERE PrescriptionId = @PrescriptionId",
                        new { dto.PrescriptionId },
                        transaction);
                }

                decimal dueOrderAmount = Math.Max(0m, netOrderAmount - dto.PayNowAmount);

                await transaction.CommitAsync();

                foreach (var log in stockAuditLogs)
                {
                    await _auditLogRepo.LogAsync(currentUserId, "StockDeduct", "MedicineStock", log.StockId,
                        oldValues: log.OldVal, newValues: log.NewVal, ipAddress: GetClientIp());
                }
                if (dto.PayNowAmount > 0m)
                {
                    await _auditLogRepo.LogAsync(currentUserId, "PharmacySettlement", "PharmacyOrder", orderId.ToString(),
                        newValues: $"Order:{orderCode}, Paid:{dto.PayNowAmount:0.00}, Method:{dto.PaymentMethod}, Ref:{dto.TransactionReference ?? "None"}",
                        ipAddress: GetClientIp());
                }
                await _auditLogRepo.LogAsync(currentUserId, "Create", "PharmacyOrder", orderId.ToString(),
                    newValues: $"Order:{orderCode}, Net:{netOrderAmount:0.00}, Paid:{dto.PayNowAmount:0.00}, Pending:{dueOrderAmount:0.00}, SourceType:Pharmacy",
                    ipAddress: GetClientIp());
                await _auditLogRepo.SaveChangesAsync();

                return Ok(new
                {
                    PharmacyOrderId = orderId,
                    OrderCode = orderCode,
                    PatientId = resolvedPatientId,
                    SourceType = "Pharmacy",
                    TotalAmount = totalAmount,
                    dto.DiscountAmount,
                    NetAmount = netOrderAmount,
                    PaidAmount = dto.PayNowAmount,
                    DueAmount = dueOrderAmount,
                    IsPaid = isOrderPaid,
                    BillCreated = false,
                    BillId = (int?)null,
                    BillCode = (string?)null,
                    Items = insertedItems,
                    Message = isOrderPaid
                        ? $"Medicines purchased and settled ({orderCode}). Inventory updated; no duplicate charge will appear in Billing."
                        : (dto.PayNowAmount > 0m
                            ? $"Medicines purchased ({orderCode}). ৳{dto.PayNowAmount:0.00} settled; remaining ৳{dueOrderAmount:0.00} recorded as pending Pharmacy line item(s) for unified billing."
                            : $"Medicines purchased ({orderCode}) and recorded as pending Pharmacy line item(s) for unified billing.")
                });
            }
            catch
            {
                if (transaction.Connection != null)
                    await transaction.RollbackAsync();
                throw;
            }
        }

        private async Task<string> GenerateUniqueOrderCodeAsync(SqlConnection conn, SqlTransaction tx)
        {
            for (int i = 0; i < 10; i++)
            {
                var candidate = $"PHO-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
                var exists = await conn.ExecuteScalarAsync<int>(
                    "SELECT COUNT(1) FROM PharmacyOrders WHERE OrderCode = @Code",
                    new { Code = candidate },
                    tx);
                if (exists == 0) return candidate;
            }
            return $"PHO-{DateTime.UtcNow:HHmmssfff}";
        }

        // ── PUT /api/pharmacy/orders/{id}/status ────────────────────────
        [HttpPut("orders/{id}/status")]
        [Authorize(Roles = "Admin,Pharmacist")]
        public async Task<IActionResult> UpdateOrderStatus(int id, [FromBody] UpdatePharmacyOrderStatusDto dto)
        {
            var order = await _pharmacyRepo.GetOrderByIdAsync(id);
            if (order == null)
                return NotFound(new { Message = "Pharmacy order not found." });

            order.Status = dto.Status;
            _pharmacyRepo.UpdateOrder(order);
            await _pharmacyRepo.SaveChangesAsync();

            return Ok(new { Message = $"Order status updated to {dto.Status}." });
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
