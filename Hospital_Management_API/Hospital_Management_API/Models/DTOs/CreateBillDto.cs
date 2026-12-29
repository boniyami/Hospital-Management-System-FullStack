using HMS.Data.Entities;

namespace Hospital_Management_API.Models.DTOs
{
    public class CreateBillDto
    {
        [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.MaxLength(20)]
        public string BillCode { get; set; } = string.Empty;
        public int PatientId { get; set; }
        public BillType BillType { get; set; }
        public decimal DiscountAmount { get; set; }
        public string? DiscountReason { get; set; }
        public decimal VatAmount { get; set; }
        [System.ComponentModel.DataAnnotations.Required]
        public List<CreateBillItemDto> Items { get; set; } = new();
    }

    public class CreateBillItemDto
    {
        [System.ComponentModel.DataAnnotations.Required]
        public string ItemDescription { get; set; } = string.Empty;
        public BillItemType ItemType { get; set; }
        public int? ReferenceId { get; set; }
        public int Quantity { get; set; } = 1;
        public decimal UnitPrice { get; set; }
    }

    public class UpdateBillDto
    {
        public decimal DiscountAmount { get; set; }
        public string? DiscountReason { get; set; }
        public decimal VatAmount { get; set; }
    }

    public class CreatePaymentDto
    {
        [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.MaxLength(20)]
        public string PaymentCode { get; set; } = string.Empty;
        public int BillId { get; set; }
        public decimal Amount { get; set; }
        public PaymentMethod PaymentMethod { get; set; }
        public string? TransactionReference { get; set; }
        public string? MFSAccountNumber { get; set; }
        public string? Notes { get; set; }
    }

    public class EligibleChargeItemDto
    {
        public string SourceType { get; set; } = string.Empty;
        public string ItemType { get; set; } = string.Empty;
        public int ReferenceId { get; set; }
        public int? LabOrderId { get; set; }
        public string SourceCode { get; set; } = string.Empty;
        public string ItemDescription { get; set; } = string.Empty;
        public int Quantity { get; set; } = 1;
        public decimal UnitPrice { get; set; }
        public decimal Amount { get; set; }
        public DateTime ServiceDate { get; set; }
        public string Status { get; set; } = string.Empty;
    }

    public class PatientEligibleChargesResponseDto
    {
        public int PatientId { get; set; }
        public string PatientCode { get; set; } = string.Empty;
        public string PatientName { get; set; } = string.Empty;
        public bool HasAppointmentCharges { get; set; }
        public bool HasLabCharges { get; set; }
        public bool HasAdmissionCharges { get; set; }
        public bool HasPharmacyCharges { get; set; }
        public int AppointmentChargeCount { get; set; }
        public int LabChargeCount { get; set; }
        public int AdmissionChargeCount { get; set; }
        public int PharmacyChargeCount { get; set; }
        public decimal AppointmentSubTotal { get; set; }
        public decimal LabSubTotal { get; set; }
        public decimal AdmissionSubTotal { get; set; }
        public decimal PharmacySubTotal { get; set; }
        public decimal SubTotal { get; set; }
        public string RecommendedBillType { get; set; } = "Appointment";
        public int UnpaidInvoiceCount { get; set; }
        public decimal UnpaidInvoiceDueAmount { get; set; }
        public List<string> UnpaidBillCodes { get; set; } = new();
        public List<EligibleChargeItemDto> Items { get; set; } = new();
    }

    public class UnifiedPatientBillSummaryDto
    {
        public int BillId { get; set; }
        public string BillCode { get; set; } = string.Empty;
        public DateTime BillDate { get; set; }
        public string BillType { get; set; } = string.Empty;
        public decimal SubTotal { get; set; }
        public decimal DiscountAmount { get; set; }
        public decimal VatAmount { get; set; }
        public decimal TotalAmount { get; set; }
        public decimal PaidAmount { get; set; }
        public decimal DueAmount { get; set; }
        public string Status { get; set; } = string.Empty;
    }

    public class UnifiedPatientLineItemDto
    {
        public int? BillItemId { get; set; }
        public int? BillId { get; set; }
        public string? BillCode { get; set; }
        public string? BillStatus { get; set; }
        public bool IsBilled { get; set; }
        public string SourceType { get; set; } = string.Empty;
        public string ItemType { get; set; } = string.Empty;
        public int? ReferenceId { get; set; }
        public string ItemDescription { get; set; } = string.Empty;
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal Amount { get; set; }
        public DateTime? ServiceDate { get; set; }
    }

    public class UnifiedPatientPaymentDto
    {
        public int PaymentId { get; set; }
        public int BillId { get; set; }
        public string BillCode { get; set; } = string.Empty;
        public string PaymentCode { get; set; } = string.Empty;
        public DateTime PaymentDate { get; set; }
        public decimal Amount { get; set; }
        public string PaymentMethod { get; set; } = string.Empty;
        public string? TransactionReference { get; set; }
        public string Status { get; set; } = string.Empty;
    }

    public class UnifiedPatientCategoryTotalDto
    {
        public string Category { get; set; } = string.Empty;
        public int ItemCount { get; set; }
        public decimal BilledAmount { get; set; }
        public decimal UnbilledAmount { get; set; }
        public decimal TotalAmount { get; set; }
    }

    public class AdmissionSegmentDto
    {
        public int AllocationId { get; set; }
        public int? ParentAllocationId { get; set; }
        public int BedId { get; set; }
        public string BedNumber { get; set; } = string.Empty;
        public string RoomNumber { get; set; } = string.Empty;
        public string RoomType { get; set; } = string.Empty;
        public DateTime AdmissionDate { get; set; }
        public DateTime? EndDate { get; set; }
        public int TotalDays { get; set; }
        public decimal DailyRate { get; set; }
        public decimal TotalCharge { get; set; }
        public int BilledDays { get; set; }
        public decimal BilledAmount { get; set; }
        public int PaidDays { get; set; }
        public decimal PaidAmount { get; set; }
        public int UnbilledDays { get; set; }
        public decimal UnbilledAmount { get; set; }
        public string Status { get; set; } = string.Empty;
        public string SettlementStatus { get; set; } = string.Empty;
        public string? BillCode { get; set; }
        public bool IsPaid { get; set; }
    }

    public class UnifiedPatientBillingResponseDto
    {
        public int PatientId { get; set; }
        public string PatientCode { get; set; } = string.Empty;
        public string PatientName { get; set; } = string.Empty;
        public string PhoneNumber { get; set; } = string.Empty;
        public bool IsCurrentlyAdmitted { get; set; }
        public string? ActiveBedInfo { get; set; }
        public decimal BilledSubTotal { get; set; }
        public decimal TotalDiscount { get; set; }
        public decimal TotalVat { get; set; }
        public decimal TotalBilled { get; set; }
        public decimal TotalPaid { get; set; }
        public decimal BilledDue { get; set; }
        public decimal UnbilledSubTotal { get; set; }
        public decimal CombinedTotal { get; set; }
        public decimal RemainingBalance { get; set; }
        public List<UnifiedPatientBillSummaryDto> Bills { get; set; } = new();
        public List<UnifiedPatientLineItemDto> LineItems { get; set; } = new();
        public List<EligibleChargeItemDto> UnbilledItems { get; set; } = new();
        public List<UnifiedPatientPaymentDto> Payments { get; set; } = new();
        public List<UnifiedPatientCategoryTotalDto> CategoryBreakdown { get; set; } = new();
        public List<AdmissionSegmentDto> AdmissionSegments { get; set; } = new();
    }
}
