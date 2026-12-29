import { CommonModule, DatePipe } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ToastService } from '../../../core/services/toast.service';
import { EmptyState } from '../../../shared/components/empty-state/empty-state';
import { Loader } from '../../../shared/components/loader/loader';
import { Modal } from '../../../shared/components/modal/modal';
import { PageHeader } from '../../../shared/components/page-header/page-header';
import { PaginatePipe, Pagination } from '../../../shared/components/pagination/pagination';
import { StatusBadge } from '../../../shared/components/status-badge/status-badge';
import { PAYMENT_METHODS } from '../../billing/billing.service';
import { PharmacyService, Prescription, PrescriptionItem, PurchasePharmacyDto } from '../pharmacy.service';

interface PurchaseRow {
  medicineId: number;
  medicineName: string;
  strength?: string;
  dosageInfo: string;
  unitPrice: number;
  availableStock: number;
  prescribedQty: number;
  buyQty: number;
  selected: boolean;
}

@Component({
  selector: 'app-prescription-list',
  standalone: true,
  imports: [CommonModule, DatePipe, FormsModule, RouterLink, PageHeader, Pagination, PaginatePipe, Loader, EmptyState, StatusBadge, Modal],
  template: `
    <app-page-header title="Prescriptions & Dispensing" subtitle="View doctor prescriptions, verify stock, purchase & bill medicines" icon="bi-prescription">
      <div class="d-flex gap-2">
        <a routerLink="/pharmacy/medicines" class="btn btn-outline-secondary d-flex align-items-center gap-2">
          <i class="bi bi-capsule"></i><span>Medicines</span>
        </a>
        <a routerLink="/billing" class="btn btn-soft-primary d-flex align-items-center gap-2">
          <i class="bi bi-receipt"></i><span>Billing</span>
        </a>
      </div>
    </app-page-header>

    <!-- Filters -->
    <div class="hms-card mb-4 p-3">
      <div class="row g-3 align-items-center">
        <div class="col-md-5">
          <div class="input-group">
            <span class="input-group-text bg-transparent border-end-0"><i class="bi bi-search text-muted"></i></span>
            <input type="text" class="form-control border-start-0 ps-0" placeholder="Search code, patient, doctor, notes..."
              [value]="search()" (input)="search.set($any($event.target).value)">
          </div>
        </div>
        <div class="col-md-3">
          <select class="form-select" [ngModel]="statusFilter()" (ngModelChange)="onStatusFilterChange($event)">
            <option value="pending">Pending Dispense</option>
            <option value="dispensed">Dispensed</option>
            <option value="all">All Prescriptions</option>
          </select>
        </div>
        <div class="col-md-4 text-md-end">
          <small class="text-muted-2">{{ filtered().length }} prescription(s) shown</small>
        </div>
      </div>
    </div>

    <div class="hms-card">
      @if (loading()) {
        <app-loader [rows]="6" />
      } @else if (!filtered().length) {
        <app-empty-state icon="bi-prescription" title="No prescriptions found" text="Try changing the filter or search term." />
      } @else {
        <div class="table-responsive">
          <table class="table hms-table mb-0 align-middle">
            <thead>
              <tr>
                <th>Code</th><th>Patient</th><th>Doctor</th><th>Date</th><th>Medicines</th><th>Status</th>
                <th class="text-end">Actions</th>
              </tr>
            </thead>
            <tbody>
              @for (p of filtered() | paginate: page() : pageSize; track p.prescriptionId) {
                <tr>
                  <td><code class="small">{{ p.prescriptionCode }}</code></td>
                  <td>
                    <div class="fw-medium">{{ getPatientName(p) }}</div>
                    @if (getPatientCode(p)) {
                      <div class="text-muted-2 small font-monospace">{{ getPatientCode(p) }}</div>
                    }
                  </td>
                  <td class="text-muted-2 small">{{ getDoctorName(p) }}</td>
                  <td class="small">{{ p.prescriptionDate | date:'mediumDate' }}</td>
                  <td class="small">
                    <span class="badge bg-primary-subtle text-primary">{{ p.items?.length || 0 }} medicine(s)</span>
                    @if (p.adviceNotes) {
                      <div class="text-muted-2 text-truncate" style="max-width: 220px;" [title]="p.adviceNotes">{{ p.adviceNotes }}</div>
                    }
                  </td>
                  <td><app-status-badge [status]="p.isDispensed ? 'Dispensed' : 'Pending'" context="prescription" /></td>
                  <td class="text-end">
                    <div class="d-inline-flex gap-1">
                      <button class="btn btn-sm btn-soft-primary" (click)="openPrescriptionModal(p)">
                        <i class="bi bi-eye me-1"></i>{{ p.isDispensed ? 'View Rx' : 'View & Purchase' }}
                      </button>
                      @if (!p.isDispensed) {
                        <button class="btn btn-sm btn-soft-success" (click)="dispense(p)" [disabled]="dispensing() === p.prescriptionId" title="Mark Dispensed Only">
                          @if (dispensing() === p.prescriptionId) {
                            <span class="spinner-border spinner-border-sm"></span>
                          } @else {
                            <i class="bi bi-check2-circle"></i>
                          }
                        </button>
                      }
                    </div>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        <app-pagination [total]="filtered().length" [pageSize]="pageSize" [(page)]="page" />
      }
    </div>

    <!-- Prescription View & Purchase Billing Modal -->
    <app-modal
      [open]="showModal()"
      [title]="'Prescription ' + (selectedPrescription()?.prescriptionCode || '')"
      icon="bi-prescription"
      size="lg"
      (closed)="closeModal()"
    >
      @if (selectedPrescription(); as rx) {
        <div class="p-3 rounded-3 hms-surface-box border mb-3">
          <div class="row g-2 small">
            <div class="col-md-4">
              <span class="text-muted-2 d-block">Patient</span>
              <strong>{{ getPatientName(rx) }}</strong>
              @if (getPatientCode(rx)) { <span class="ms-1 font-monospace text-muted-2">({{ getPatientCode(rx) }})</span> }
            </div>
            <div class="col-md-4">
              <span class="text-muted-2 d-block">Doctor</span>
              <strong>{{ getDoctorName(rx) }}</strong>
            </div>
            <div class="col-md-4">
              <span class="text-muted-2 d-block">Date & Status</span>
              <span>{{ rx.prescriptionDate | date:'mediumDate' }}</span>
              <span class="ms-2 badge" [class.bg-success]="rx.isDispensed" [class.bg-warning]="!rx.isDispensed" [class.text-dark]="!rx.isDispensed">
                {{ rx.isDispensed ? 'Dispensed' : 'Pending' }}
              </span>
            </div>
            @if (rx.adviceNotes) {
              <div class="col-12 mt-2 pt-2 border-top">
                <span class="text-muted-2">Doctor Advice:</span> {{ rx.adviceNotes }}
              </div>
            }
          </div>
        </div>

        <h6 class="fw-semibold mb-2">Prescribed Medicines</h6>
        @if (purchaseRows().length === 0) {
          <div class="alert alert-warning small">No medicine line items attached to this prescription.</div>
        } @else {
          <div class="table-responsive border rounded-3 mb-3">
            <table class="table table-sm align-middle mb-0">
              <thead>
                <tr>
                  @if (!rx.isDispensed) { <th style="width: 36px;">Buy</th> }
                  <th>Medicine & Dosage</th>
                  <th class="text-center">In Stock</th>
                  <th class="text-end">Unit Price</th>
                  <th class="text-center">Rx Qty</th>
                  @if (!rx.isDispensed) { <th style="width: 90px;" class="text-center">Buy Qty</th> }
                  <th class="text-end">Subtotal</th>
                </tr>
              </thead>
              <tbody>
                @for (row of purchaseRows(); track row.medicineId) {
                  <tr>
                    @if (!rx.isDispensed) {
                      <td>
                        <input
                          type="checkbox"
                          class="form-check-input"
                          [checked]="row.selected"
                          [disabled]="row.availableStock <= 0"
                          (change)="toggleRowSelected(row.medicineId, $any($event.target).checked)"
                        />
                      </td>
                    }
                    <td>
                      <div class="fw-semibold">
                        {{ row.medicineName }}
                        @if (row.strength) { <span class="text-muted-2 small fw-normal">({{ row.strength }})</span> }
                      </div>
                      @if (row.dosageInfo) {
                        <div class="text-muted-2 small">{{ row.dosageInfo }}</div>
                      }
                    </td>
                    <td class="text-center">
                      <span
                        class="badge"
                        [class.bg-success-subtle]="row.availableStock >= row.buyQty && row.availableStock > 0"
                        [class.text-success-emphasis]="row.availableStock >= row.buyQty && row.availableStock > 0"
                        [class.bg-danger-subtle]="row.availableStock <= 0 || row.availableStock < row.buyQty"
                        [class.text-danger-emphasis]="row.availableStock <= 0 || row.availableStock < row.buyQty"
                      >
                        {{ row.availableStock }}
                      </span>
                    </td>
                    <td class="text-end">৳ {{ row.unitPrice | number:'1.2-2' }}</td>
                    <td class="text-center">{{ row.prescribedQty }}</td>
                    @if (!rx.isDispensed) {
                      <td>
                        <input
                          type="number"
                          class="form-control form-control-sm text-center"
                          min="1"
                          [max]="row.availableStock"
                          [disabled]="!row.selected || row.availableStock <= 0"
                          [value]="row.buyQty"
                          (input)="updateRowQty(row.medicineId, $any($event.target).value)"
                        />
                      </td>
                    }
                    <td class="text-end fw-semibold">
                      ৳ {{ ((row.selected ? row.buyQty : row.prescribedQty) * row.unitPrice) | number:'1.2-2' }}
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }

        @if (!rx.isDispensed && purchaseRows().length > 0) {
          <div class="p-3 rounded-3 hms-surface-box border mb-3">
            <div class="row g-3 align-items-end">
              <div class="col-md-4">
                <label class="form-label small">Discount (৳)</label>
                <input
                  type="number"
                  class="form-control form-control-sm text-end"
                  min="0"
                  [ngModel]="discountAmount()"
                  (ngModelChange)="discountAmount.set(+$event || 0)"
                />
              </div>
              <div class="col-md-4">
                <label class="form-label small">Pay Now (৳)</label>
                <input
                  type="number"
                  class="form-control form-control-sm text-end fw-bold"
                  min="0"
                  [max]="netPayable()"
                  [ngModel]="payNowAmount()"
                  (ngModelChange)="payNowAmount.set(+$event || 0)"
                />
              </div>
              <div class="col-md-4">
                <label class="form-label small">Payment Method</label>
                <select class="form-select form-select-sm" [ngModel]="paymentMethod()" (ngModelChange)="paymentMethod.set($event)">
                  @for (m of paymentMethods; track m) {
                    <option [value]="m">{{ m }}</option>
                  }
                </select>
              </div>
              <div class="col-12">
                <div class="alert alert-info py-2 px-3 mb-0 small">
                  <i class="bi bi-info-circle-fill me-2"></i>
                  @if ((payNowAmount() || 0) >= netPayable() && netPayable() > 0) {
                    <strong>Immediate Pharmacy Settlement:</strong> Full payment will settle these medicine line items now (no separate invoice; excluded from future pending billing).
                  } @else {
                    <strong>Unified Line-Item Billing:</strong> Purchased medicines are recorded strictly as <span class="font-monospace">Pharmacy</span> line items for this patient (no separate invoice created) and will appear automatically when creating/loading the unified bill.
                  }
                </div>
              </div>
            </div>

            <hr class="my-2" />
            <div class="d-flex flex-wrap justify-content-between align-items-center small">
              <div>
                <span class="text-muted-2">Subtotal:</span> <strong>৳ {{ selectedSubtotal() | number:'1.2-2' }}</strong>
                <span class="mx-2 text-muted-2">|</span>
                <span class="text-muted-2">Net Total:</span> <strong class="text-primary fs-6">৳ {{ netPayable() | number:'1.2-2' }}</strong>
              </div>
              <div>
                <span class="text-muted-2">Pending Pharmacy Line-Item Balance:</span>
                <strong [class.text-danger]="remainingDueAfterPayNow() > 0" [class.text-success]="remainingDueAfterPayNow() <= 0">
                  ৳ {{ remainingDueAfterPayNow() | number:'1.2-2' }}
                </strong>
              </div>
            </div>
          </div>
        }
      }

      <div modal-footer>
        <button type="button" class="btn btn-soft-secondary" (click)="closeModal()">Close</button>
        @if (selectedPrescription() && !selectedPrescription()!.isDispensed && purchaseRows().length > 0) {
          <button
            type="button"
            class="btn btn-gradient"
            (click)="submitPurchase()"
            [disabled]="purchasing() || !hasValidSelectedItems()"
          >
            @if (purchasing()) {
              <span class="spinner-border spinner-border-sm me-1"></span> Processing Purchase...
            } @else {
              <i class="bi bi-bag-check me-1"></i> Complete Pharmacy Checkout
            }
          </button>
        }
      </div>
    </app-modal>
  `,
})
export class PrescriptionList implements OnInit {
  private svc = inject(PharmacyService);
  private toast = inject(ToastService);

  readonly paymentMethods = PAYMENT_METHODS;

  prescriptions = signal<Prescription[]>([]);
  loading = signal(true);
  dispensing = signal<number | null>(null);
  purchasing = signal(false);
  search = signal('');
  statusFilter = signal<'pending' | 'dispensed' | 'all'>('pending');
  page = signal(1);
  pageSize = 10;

  // View & Purchase Modal state
  showModal = signal(false);
  selectedPrescription = signal<Prescription | null>(null);
  purchaseRows = signal<PurchaseRow[]>([]);
  discountAmount = signal(0);
  payNowAmount = signal(0);
  paymentMethod = signal<string>('Cash');

  readonly selectedSubtotal = computed(() =>
    this.purchaseRows()
      .filter(r => r.selected && r.buyQty > 0)
      .reduce((sum, r) => sum + r.buyQty * r.unitPrice, 0)
  );

  readonly netPayable = computed(() =>
    Math.max(0, this.selectedSubtotal() - Math.max(0, this.discountAmount() || 0))
  );

  readonly remainingDueAfterPayNow = computed(() =>
    Math.max(0, this.netPayable() - Math.max(0, this.payNowAmount() || 0))
  );

  cleanName(name?: string | null): string {
    if (!name) return '';
    return name.replace(/\s*-\s*$/, '').trim();
  }

  getPatientName(p: Prescription): string {
    if (p.patientName) return this.cleanName(p.patientName);
    if (p.patient?.firstName) return this.cleanName(`${p.patient.firstName} ${p.patient.lastName || ''}`);
    return `Patient #${p.patientId}`;
  }

  getPatientCode(p: Prescription): string {
    return p.patientCode || p.patient?.patientCode || '';
  }

  getDoctorName(p: Prescription): string {
    const raw = p.doctorName || (p.doctor?.firstName ? `${p.doctor.firstName} ${p.doctor.lastName || ''}` : '');
    const cleaned = this.cleanName(raw);
    if (!cleaned) return `Doctor #${p.doctorId}`;
    return /^(dr\.|prof\.|assoc\.|asst\.)/i.test(cleaned) ? cleaned : `Dr. ${cleaned}`;
  }

  filtered = computed(() => {
    const t = this.search().toLowerCase();
    return this.prescriptions().filter(p =>
      !t || `${p.prescriptionCode} ${this.getPatientName(p)} ${this.getPatientCode(p)} ${this.getDoctorName(p)} ${p.adviceNotes ?? ''}`.toLowerCase().includes(t)
    );
  });

  ngOnInit() { this.load(); }

  onStatusFilterChange(val: 'pending' | 'dispensed' | 'all') {
    this.statusFilter.set(val);
    this.page.set(1);
    this.load();
  }

  load() {
    this.loading.set(true);
    const f = this.statusFilter();
    const dispensedParam = f === 'all' ? undefined : f === 'dispensed';
    this.svc.getAllPrescriptions(dispensedParam).subscribe({
      next: (p) => { this.prescriptions.set(p ?? []); this.loading.set(false); },
      error: (e) => { this.toast.apiError(e); this.loading.set(false); },
    });
  }

  openPrescriptionModal(p: Prescription) {
    this.selectedPrescription.set(p);
    this.discountAmount.set(0);
    this.paymentMethod.set('Cash');

    const rows: PurchaseRow[] = (p.items || []).map((item: PrescriptionItem) => {
      const avail = Number(item.availableStock ?? 0);
      const rxQty = Math.max(1, Number(item.quantity || 1));
      const dosageParts = [item.dosageInstruction, item.frequency, item.duration, item.instructions].filter(Boolean);
      const defaultQty = avail > 0 ? Math.min(rxQty, avail) : 0;
      return {
        medicineId: item.medicineId,
        medicineName: item.medicineName || `Medicine #${item.medicineId}`,
        strength: item.strength,
        dosageInfo: dosageParts.join(' • '),
        unitPrice: Number(item.unitPrice ?? 0),
        availableStock: avail,
        prescribedQty: rxQty,
        buyQty: defaultQty > 0 ? defaultQty : rxQty,
        selected: avail > 0
      };
    });

    this.purchaseRows.set(rows);
    this.payNowAmount.set(0);
    this.showModal.set(true);
  }

  closeModal() {
    this.showModal.set(false);
    this.selectedPrescription.set(null);
    this.purchaseRows.set([]);
  }

  toggleRowSelected(medicineId: number, selected: boolean) {
    this.purchaseRows.update(rows =>
      rows.map(r => r.medicineId === medicineId ? { ...r, selected } : r)
    );
  }

  updateRowQty(medicineId: number, rawQty: string) {
    const qty = Math.max(1, Number(rawQty) || 1);
    this.purchaseRows.update(rows =>
      rows.map(r => r.medicineId === medicineId ? { ...r, buyQty: qty } : r)
    );
  }

  hasValidSelectedItems(): boolean {
    const chosen = this.purchaseRows().filter(r => r.selected);
    return chosen.length > 0 && chosen.every(r => r.buyQty > 0 && r.buyQty <= r.availableStock);
  }

  submitPurchase() {
    const rx = this.selectedPrescription();
    if (!rx || !this.hasValidSelectedItems()) {
      this.toast.error('Please select at least one in-stock medicine with a valid quantity.');
      return;
    }

    const chosen = this.purchaseRows().filter(r => r.selected);
    const methodIdx = PAYMENT_METHODS.indexOf(this.paymentMethod() as typeof PAYMENT_METHODS[number]);
    const dto: PurchasePharmacyDto = {
      patientId: rx.patientId,
      prescriptionId: rx.prescriptionId,
      discountAmount: Math.max(0, Number(this.discountAmount() || 0)),
      payNowAmount: Math.min(this.netPayable(), Math.max(0, Number(this.payNowAmount() || 0))),
      paymentMethod: methodIdx >= 0 ? methodIdx : 0,
      items: chosen.map(r => ({
        medicineId: r.medicineId,
        quantity: r.buyQty
      }))
    };

    this.purchasing.set(true);
    this.svc.purchaseMedicines(dto).subscribe({
      next: (res) => {
        this.purchasing.set(false);
        this.toast.success(res.message || `Pharmacy checkout completed (${res.orderCode}).`);
        this.closeModal();
        this.load();
      },
      error: (e) => {
        this.purchasing.set(false);
        this.toast.apiError(e);
      }
    });
  }

  dispense(p: Prescription) {
    this.dispensing.set(p.prescriptionId);
    this.svc.dispensePrescription(p.prescriptionId).subscribe({
      next: () => { this.toast.success('Prescription marked dispensed.'); this.dispensing.set(null); this.load(); },
      error: (e) => { this.toast.apiError(e); this.dispensing.set(null); },
    });
  }
}
