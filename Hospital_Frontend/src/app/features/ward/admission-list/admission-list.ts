import { CommonModule, DatePipe, DecimalPipe } from '@angular/common';
import { Component, ElementRef, OnInit, ViewChild, computed, inject, signal } from '@angular/core';
import { FormBuilder, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../core/services/auth.service';
import { ToastService } from '../../../core/services/toast.service';
import { extractApiError } from '../../../core/utils/error.util';
import { EmptyState } from '../../../shared/components/empty-state/empty-state';
import { Loader } from '../../../shared/components/loader/loader';
import { PageHeader } from '../../../shared/components/page-header/page-header';
import { PaginatePipe, Pagination } from '../../../shared/components/pagination/pagination';
import { StatusBadge } from '../../../shared/components/status-badge/status-badge';
import { ActiveAllocation, AvailableBed, DischargeCheckResponse, DoctorLookup, PatientLookup, WardService } from '../ward.service';

@Component({
  selector: 'app-admission-list',
  standalone: true,
  imports: [CommonModule, DatePipe, DecimalPipe, FormsModule, ReactiveFormsModule, RouterLink,
    PageHeader, Pagination, PaginatePipe, Loader, EmptyState, StatusBadge],
  template: `
    <app-page-header title="Inpatient Admissions" subtitle="Manage patient admissions and discharges" icon="bi-hospital">
      <a routerLink="/ward" class="btn btn-outline-secondary d-flex align-items-center gap-2">
        <i class="bi bi-hospital"></i><span>Rooms</span>
      </a>
      <a routerLink="/ward/beds" class="btn btn-outline-primary d-flex align-items-center gap-2">
        <i class="bi bi-grid-3x3-gap"></i><span>Beds</span>
      </a>
      @if (canAdmit()) {
        <button class="btn btn-gradient d-flex align-items-center gap-2" (click)="openAdmit()">
          <i class="bi bi-person-plus-fill"></i><span>Admit Patient</span>
        </button>
      }
    </app-page-header>

    <!-- Filter -->
    <div class="hms-card mb-4 p-3">
      <div class="row g-3 align-items-center">
        <div class="col-md-5">
          <div class="input-group">
            <span class="input-group-text bg-transparent border-end-0"><i class="bi bi-search text-muted"></i></span>
            <input type="text" class="form-control border-start-0 ps-0" placeholder="Search patient, bed, room..."
              [value]="search()" (input)="search.set($any($event.target).value)">
          </div>
        </div>
        <div class="col-md-4">
          <div class="btn-group btn-group-sm" role="group">
            <button type="button" class="btn"
              [class.btn-primary]="statusFilter() === 'Active'"
              [class.btn-outline-secondary]="statusFilter() !== 'Active'"
              (click)="statusFilter.set('Active')">Active</button>
            <button type="button" class="btn"
              [class.btn-info]="statusFilter() === 'Transferred'"
              [class.btn-outline-secondary]="statusFilter() !== 'Transferred'"
              (click)="statusFilter.set('Transferred')">Transferred</button>
            <button type="button" class="btn"
              [class.btn-secondary]="statusFilter() === 'Discharged'"
              [class.btn-outline-secondary]="statusFilter() !== 'Discharged'"
              (click)="statusFilter.set('Discharged')">Discharged</button>
            <button type="button" class="btn"
              [class.btn-dark]="statusFilter() === ''"
              [class.btn-outline-secondary]="statusFilter() !== ''"
              (click)="statusFilter.set('')">All</button>
          </div>
        </div>
        <div class="col-md-3 text-md-end"><small class="text-muted-2">{{ filtered().length }} admission(s)</small></div>
      </div>
    </div>

    <div class="hms-card">
      @if (loading()) {
        <app-loader [rows]="6" />
      } @else if (!filtered().length) {
        <app-empty-state icon="bi-hospital" title="No admissions found" text="Click 'Admit Patient' to assign an inpatient bed." />
      } @else {
        <div class="table-responsive">
          <table class="table hms-table mb-0 align-middle">
            <thead>
              <tr>
                <th>Patient</th><th>Bed / Room</th><th>Doctor</th>
                <th>Admitted</th><th>Expected Discharge</th><th>Status</th>
                @if (canAdmit()) { <th class="text-end">Actions</th> }
              </tr>
            </thead>
            <tbody>
              @for (a of filtered() | paginate: page() : pageSize; track a.allocationId) {
                <tr>
                  <td>
                    <div class="fw-medium">{{ cleanName(a.patientName) }}</div>
                    <div class="text-muted-2 small font-monospace">{{ a.patientCode }}</div>
                  </td>
                  <td>
                    <div class="fw-medium small">Bed {{ a.bedNumber }} / Room {{ a.roomNumber }} <span class="text-muted-2">({{ a.roomType }})</span></div>
                    @if (a.dailyChargeAmount) {
                      <div class="small text-primary fw-semibold">
                        ৳{{ a.dailyChargeAmount | number:'1.0-0' }}/day
                        @if (a.stayDays) { · {{ a.stayDays }}d }
                        @if (a.isPaid) {
                          <span class="badge bg-success-subtle text-success-emphasis ms-1">Paid</span>
                        }
                      </div>
                    }
                  </td>
                  <td class="text-muted-2 small">{{ formatDoctorName(a.doctorName) || '—' }}</td>
                  <td class="small">{{ a.admissionDate | date:'mediumDate' }}</td>
                  <td class="small text-muted-2">{{ a.expectedDischargeDate ? (a.expectedDischargeDate | date:'mediumDate') : '—' }}</td>
                  <td><app-status-badge [status]="a.status" context="admission" /></td>
                  @if (canAdmit()) {
                    <td class="text-end">
                      @if (String(a.status).toLowerCase() === 'active') {
                        <div class="d-inline-flex gap-1">
                          <button class="btn btn-sm btn-soft-info" (click)="openTransfer(a)" title="Transfer Bed / Room">
                            <i class="bi bi-arrow-left-right me-1"></i>Transfer
                          </button>
                          <button class="btn btn-sm btn-soft-warning" (click)="openDischarge(a)">
                            <i class="bi bi-box-arrow-right me-1"></i>Discharge
                          </button>
                        </div>
                      }
                    </td>
                  }
                </tr>
              }
            </tbody>
          </table>
        </div>
        <app-pagination [total]="filtered().length" [pageSize]="pageSize" [(page)]="page" />
      }
    </div>

    <!-- Admit Modal -->
    <div class="modal fade" #admitRef tabindex="-1" aria-hidden="true">
      <div class="modal-dialog modal-lg modal-dialog-centered">
        <div class="modal-content border-0 shadow-lg">
          <div class="modal-header">
            <h5 class="modal-title fw-bold">Admit Patient to Ward / Bed</h5>
            <button type="button" class="btn-close" data-bs-dismiss="modal"></button>
          </div>
          <div class="modal-body p-4">
            <form [formGroup]="admitForm" (ngSubmit)="saveAdmit()">
              <div class="row g-3">
                <div class="col-md-6">
                  <label class="form-label fw-medium">Patient <span class="text-danger">*</span></label>
                  <select class="form-select hms-input" formControlName="patientId" [class.is-invalid]="admitInv('patientId')">
                    <option [ngValue]="null" disabled>— Select Patient —</option>
                    @for (p of patients(); track p.patientId) {
                      <option [ngValue]="p.patientId">{{ cleanName(p.firstName + ' ' + p.lastName) }} ({{ p.patientCode }})</option>
                    }
                  </select>
                  <div class="invalid-feedback">Please select a patient.</div>
                </div>
                <div class="col-md-6">
                  <label class="form-label fw-medium">Available Bed <span class="text-danger">*</span></label>
                  <select class="form-select hms-input" formControlName="bedId" [class.is-invalid]="admitInv('bedId')">
                    <option [ngValue]="null" disabled>— Select Available Bed —</option>
                    @for (b of availableBeds(); track b.bedId) {
                      <option [ngValue]="b.bedId">Bed {{ b.bedNumber }} — Room {{ b.roomNumber }} ({{ b.roomType }})@if (b.dailyChargeAmount) { · ৳{{ b.dailyChargeAmount | number:'1.0-0' }}/day }</option>
                    }
                  </select>
                  <div class="invalid-feedback">Please select an available bed.</div>
                </div>
                <div class="col-md-6">
                  <label class="form-label fw-medium">Admitting Doctor</label>
                  <select class="form-select hms-input" formControlName="admittedByDoctorId">
                    <option [ngValue]="null">— Optional —</option>
                    @for (d of doctors(); track d.doctorId) {
                      <option [ngValue]="d.doctorId">{{ formatDoctorName(d.firstName + ' ' + d.lastName) }}</option>
                    }
                  </select>
                </div>
                <div class="col-md-6">
                  <label class="form-label fw-medium">Expected Discharge Date</label>
                  <input type="date" class="form-control hms-input" formControlName="expectedDischargeDate">
                </div>
                <div class="col-12">
                  <label class="form-label fw-medium">Admission Reason / Diagnosis <span class="text-danger">*</span></label>
                  <textarea class="form-control hms-input" formControlName="admissionReason" rows="2"
                    placeholder="Reason for inpatient admission..." [class.is-invalid]="admitInv('admissionReason')"></textarea>
                  <div class="invalid-feedback">Admission reason is required.</div>
                </div>
              </div>
              <div class="d-flex justify-content-end gap-2 mt-4 pt-3 border-top">
                <button type="button" class="btn btn-soft-secondary" data-bs-dismiss="modal">Cancel</button>
                <button type="submit" class="btn btn-gradient" [disabled]="saving()">
                  @if (saving()) { <span class="spinner-border spinner-border-sm me-1"></span> } Admit Patient
                </button>
              </div>
            </form>
          </div>
        </div>
      </div>
    </div>

    <!-- Transfer Bed / Room Modal -->
    <div class="modal fade" #transferRef tabindex="-1" aria-hidden="true">
      <div class="modal-dialog modal-dialog-centered">
        <div class="modal-content border-0 shadow-lg">
          <div class="modal-header">
            <h5 class="modal-title fw-bold"><i class="bi bi-arrow-left-right me-2 text-info"></i>Transfer Bed / Room / Cabin</h5>
            <button type="button" class="btn-close" data-bs-dismiss="modal"></button>
          </div>
          <div class="modal-body p-4">
            @if (transferTarget(); as t) {
              <div class="p-3 rounded-3 hms-surface-box border small mb-3">
                <div class="fw-semibold">{{ cleanName(t.patientName) }} <span class="font-monospace text-muted-2">({{ t.patientCode }})</span></div>
                <div class="text-muted-2 mt-1">
                  Current Stay: <strong>Bed {{ t.bedNumber }} / Room {{ t.roomNumber }} ({{ t.roomType }})</strong>
                  @if (t.dailyChargeAmount) { · ৳{{ t.dailyChargeAmount | number:'1.0-0' }}/day }
                </div>
                <div class="text-muted-2 mt-1">The current stay closes as a billable segment without discharging the patient.</div>
              </div>
            }

            <form [formGroup]="transferForm" (ngSubmit)="saveTransfer()">
              <div class="mb-3">
                <label class="form-label fw-medium">Destination Available Bed / Room <span class="text-danger">*</span></label>
                <select class="form-select hms-input" formControlName="newBedId">
                  <option [ngValue]="null" disabled>— Select Destination Bed —</option>
                  @for (b of availableBeds(); track b.bedId) {
                    <option [ngValue]="b.bedId">Bed {{ b.bedNumber }} — Room {{ b.roomNumber }} ({{ b.roomType }})@if (b.dailyChargeAmount) { · ৳{{ b.dailyChargeAmount | number:'1.0-0' }}/day }</option>
                  }
                </select>
              </div>
              <div class="mb-3">
                <label class="form-label fw-medium">Expected Discharge Date (Optional)</label>
                <input type="date" class="form-control hms-input" formControlName="expectedDischargeDate">
              </div>
              <div class="mb-3">
                <label class="form-label fw-medium">Transfer Reason / Notes</label>
                <textarea class="form-control hms-input" rows="2" formControlName="transferReason" placeholder="e.g. Upgraded to Private Cabin / Stepped down from ICU"></textarea>
              </div>
              <div class="d-flex justify-content-end gap-2 mt-4 pt-3 border-top">
                <button type="button" class="btn btn-soft-secondary" data-bs-dismiss="modal">Cancel</button>
                <button type="submit" class="btn btn-gradient" [disabled]="saving() || transferForm.invalid">
                  @if (saving()) { <span class="spinner-border spinner-border-sm me-1"></span> } Confirm Transfer
                </button>
              </div>
            </form>
          </div>
        </div>
      </div>
    </div>

    <!-- Discharge Modal -->
    <div class="modal fade" #dischargeRef tabindex="-1" aria-hidden="true">
      <div class="modal-dialog modal-lg modal-dialog-centered">
        <div class="modal-content border-0 shadow-lg">
          <div class="modal-header">
            <h5 class="modal-title fw-bold">Discharge Patient</h5>
            <button type="button" class="btn-close" data-bs-dismiss="modal"></button>
          </div>
          <div class="modal-body p-4">
            <p class="text-muted-2 mb-3 small">
              Patient: <strong>{{ cleanName(dischargeTarget()?.patientName) }}</strong>
              @if (dischargeTarget()?.patientCode) {
                <span class="font-monospace ms-1">({{ dischargeTarget()?.patientCode }})</span>
              }
            </p>

            @if (checkingDischarge()) {
              <div class="p-3 rounded-3 hms-surface-box text-center small mb-3">
                <span class="spinner-border spinner-border-sm text-primary me-2"></span>
                Calculating stay segments &amp; verifying outstanding dues...
              </div>
            } @else if (dischargeCheck(); as chk) {
              @if (chk.segments?.length) {
                <div class="table-responsive border rounded-3 mb-3">
                  <table class="table table-sm mb-0 small">
                    <thead>
                      <tr>
                        <th>Room / Bed Segment</th>
                        <th class="text-center">Days</th>
                        <th class="text-end">Rate/Day</th>
                        <th class="text-end">Total</th>
                        <th class="text-center">Settlement</th>
                      </tr>
                    </thead>
                    <tbody>
                      @for (seg of chk.segments!; track seg.allocationId) {
                        <tr>
                          <td>
                            <div class="fw-medium">{{ seg.roomType }} Room {{ seg.roomNumber }} / Bed {{ seg.bedNumber }}</div>
                            <div class="text-muted-2">{{ seg.status }} · {{ seg.admissionDate | date:'shortDate' }}</div>
                          </td>
                          <td class="text-center">{{ seg.totalDays }}</td>
                          <td class="text-end">৳{{ seg.dailyRate | number:'1.0-0' }}</td>
                          <td class="text-end fw-semibold">৳{{ seg.totalCharge | number:'1.2-2' }}</td>
                          <td class="text-center">
                            @if (seg.settlementStatus === 'Paid') {
                              <span class="badge bg-success-subtle text-success-emphasis">Paid (Excluded)</span>
                            } @else if (seg.settlementStatus === 'Billed') {
                              <span class="badge bg-warning-subtle text-warning-emphasis">In Bill {{ seg.billCode || '' }}</span>
                            } @else {
                              <span class="badge bg-secondary-subtle text-secondary-emphasis">{{ seg.settlementStatus }}</span>
                            }
                          </td>
                        </tr>
                      }
                    </tbody>
                  </table>
                </div>
              }

              <div class="p-3 rounded-3 hms-surface-box small mb-3">
                <div class="d-flex justify-content-between mb-1">
                  <span class="text-muted-2">Total Stay Duration Across Segment(s):</span>
                  <span class="fw-semibold">{{ chk.totalDays }} day(s)</span>
                </div>
                <div class="d-flex justify-content-between mb-1">
                  <span class="text-muted-2">Total Stay Charge (All Segments):</span>
                  <span class="fw-semibold">৳{{ chk.totalAdmissionCharge | number:'1.2-2' }}</span>
                </div>
                @if (chk.paidAdmissionCharge > 0) {
                  <div class="d-flex justify-content-between mb-1 text-success">
                    <span>Already Paid Stay Segments (Excluded):</span>
                    <span class="fw-semibold">- ৳{{ chk.paidAdmissionCharge | number:'1.2-2' }}</span>
                  </div>
                }
                <div class="d-flex justify-content-between pt-2 mt-2 border-top">
                  <span class="fw-bold">Remaining Patient Balance:</span>
                  <span class="fw-bold fs-6" [class.text-danger]="chk.totalRemainingBalance > 0" [class.text-success]="chk.totalRemainingBalance <= 0">
                    ৳{{ chk.totalRemainingBalance | number:'1.2-2' }}
                  </span>
                </div>
              </div>

              @if (chk.totalRemainingBalance > 0) {
                <div class="alert alert-danger small mb-3">
                  <div class="fw-bold mb-1">
                    <i class="bi bi-shield-exclamation me-1"></i>Discharge Blocked — Pending Dues
                  </div>
                  <div>
                    Outstanding balance of <strong>৳{{ chk.totalRemainingBalance | number:'1.2-2' }}</strong> must be settled before discharge.
                    @if (chk.unpaidBillCodes.length) {
                      <div class="mt-1">Unpaid Bill(s): <strong class="font-monospace">{{ chk.unpaidBillCodes.join(', ') }}</strong></div>
                    }
                    @if (chk.unbilledChargesDue > 0) {
                      <div class="mt-1">Unbilled Charges: <strong>৳{{ chk.unbilledChargesDue | number:'1.2-2' }}</strong></div>
                    }
                  </div>
                  <div class="mt-2">
                    <button type="button" class="btn btn-sm btn-outline-danger" (click)="goToBillingForPatient(chk.patientId, chk.unbilledChargesDue > 0)">
                      <i class="bi bi-receipt me-1"></i>Go to Billing &amp; Settle Dues
                    </button>
                  </div>
                </div>

                @if (isAdmin()) {
                  <div class="p-3 rounded-3 border border-warning bg-warning-subtle mb-3 small">
                    <div class="form-check form-switch">
                      <input class="form-check-input" type="checkbox" id="overrideDues" [(ngModel)]="overridePendingDues">
                      <label class="form-check-label fw-semibold" for="overrideDues">
                        Admin Override: Record Authorized Pending-Dues Settlement
                      </label>
                    </div>
                    @if (overridePendingDues) {
                      <div class="mt-2">
                        <label class="form-label fw-medium mb-1">Recorded Settlement / Override Reason <span class="text-danger">*</span></label>
                        <input type="text" class="form-control form-control-sm" [(ngModel)]="overrideReason"
                          placeholder="e.g. Corporate guarantee / Approved credit / Charity waiver #104">
                      </div>
                    }
                  </div>
                }
              } @else {
                <div class="alert alert-success small py-2 mb-3">
                  <i class="bi bi-check-circle-fill me-1"></i>All patient dues are settled. Ready for discharge & bed release.
                </div>
              }
            }

            @if (dischargeError()) {
              <div class="alert alert-danger small py-2 mb-3">
                <i class="bi bi-exclamation-octagon-fill me-1"></i>{{ dischargeError() }}
              </div>
            }

            <label class="form-label fw-medium">Discharge Reason / Summary</label>
            <textarea class="form-control hms-input" rows="3" [(ngModel)]="dischargeReason"
              placeholder="Clinical summary, discharge notes..."></textarea>
            <div class="d-flex justify-content-end gap-2 mt-4 pt-3 border-top">
              <button type="button" class="btn btn-soft-secondary" data-bs-dismiss="modal">Cancel</button>
              <button class="btn btn-warning" (click)="saveDischarge()"
                [disabled]="saving() || checkingDischarge() || (!!dischargeCheck() && dischargeCheck()!.totalRemainingBalance > 0 && (!isAdmin() || !overridePendingDues || !overrideReason.trim()))">
                @if (saving()) { <span class="spinner-border spinner-border-sm me-1"></span> }
                <i class="bi bi-box-arrow-right me-1"></i>Confirm Discharge
              </button>
            </div>
          </div>
        </div>
      </div>
    </div>
  `,
})
export class AdmissionList implements OnInit {
  private svc = inject(WardService);
  private auth = inject(AuthService);
  private toast = inject(ToastService);
  private fb = inject(FormBuilder);
  private router = inject(Router);

  @ViewChild('admitRef') admitRef!: ElementRef;
  @ViewChild('transferRef') transferRef!: ElementRef;
  @ViewChild('dischargeRef') dischargeRef!: ElementRef;

  readonly String = String;
  admissions = signal<ActiveAllocation[]>([]);
  patients = signal<PatientLookup[]>([]);
  availableBeds = signal<AvailableBed[]>([]);
  doctors = signal<DoctorLookup[]>([]);
  loading = signal(true);
  saving = signal(false);
  search = signal('');
  statusFilter = signal('Active');
  page = signal(1);
  pageSize = 10;
  transferTarget = signal<ActiveAllocation | null>(null);
  dischargeTarget = signal<ActiveAllocation | null>(null);
  dischargeCheck = signal<DischargeCheckResponse | null>(null);
  checkingDischarge = signal(false);
  dischargeError = signal<string | null>(null);
  dischargeReason = '';
  overridePendingDues = false;
  overrideReason = '';

  canAdmit = computed(() => this.auth.hasRole('Admin', 'Doctor', 'Nurse', 'Receptionist'));
  isAdmin = computed(() => this.auth.hasRole('Admin'));

  cleanName(name?: string | null): string {
    if (!name) return '';
    return name.replace(/\s*-\s*$/, '').trim();
  }

  formatDoctorName(name?: string | null): string {
    const cleaned = this.cleanName(name);
    if (!cleaned) return '';
    return /^(dr\.|prof\.|assoc\.|asst\.)/i.test(cleaned) ? cleaned : `Dr. ${cleaned}`;
  }

  filtered = computed(() => {
    const t = this.search().toLowerCase();
    const s = this.statusFilter();
    return this.admissions().filter((a: ActiveAllocation) =>
      (!t || `${this.cleanName(a.patientName)} ${a.patientCode ?? ''} ${a.bedNumber} ${a.roomNumber}`.toLowerCase().includes(t)) &&
      (!s || String(a.status).toLowerCase() === s.toLowerCase())
    );
  });

  admitForm = this.fb.group({
    patientId: [null as number | null, Validators.required],
    bedId: [null as number | null, Validators.required],
    admittedByDoctorId: [null as number | null],
    expectedDischargeDate: [null as string | null],
    admissionReason: ['', Validators.required],
  });

  transferForm = this.fb.group({
    newBedId: [null as number | null, Validators.required],
    expectedDischargeDate: [null as string | null],
    transferReason: [''],
  });

  admitInv(c: string) {
    const ctrl = this.admitForm.get(c);
    return ctrl?.invalid && (ctrl.touched || ctrl.dirty);
  }

  ngOnInit() {
    this.load();
    this.svc.getPatients().subscribe({ next: p => this.patients.set(p ?? []), error: () => {} });
    this.svc.getDoctors().subscribe({ next: d => this.doctors.set(d ?? []), error: () => {} });
  }

  load() {
    this.loading.set(true);
    this.svc.getActiveAllocations().subscribe({
      next: (a: ActiveAllocation[]) => { this.admissions.set(a ?? []); this.loading.set(false); },
      error: (e: any) => { this.toast.apiError(e); this.loading.set(false); },
    });
    this.svc.getAvailableBeds().subscribe({
      next: (b: AvailableBed[]) => this.availableBeds.set(b ?? []),
      error: () => {},
    });
  }

  openAdmit() {
    this.svc.getAvailableBeds().subscribe({ next: b => this.availableBeds.set(b ?? []), error: () => {} });
    this.admitForm.reset({
      patientId: this.patients()[0]?.patientId ?? null,
      bedId: this.availableBeds()[0]?.bedId ?? null,
      admittedByDoctorId: this.doctors()[0]?.doctorId ?? null,
      expectedDischargeDate: null,
      admissionReason: '',
    });
    (window as any).bootstrap.Modal.getOrCreateInstance(this.admitRef.nativeElement).show();
  }

  saveAdmit() {
    if (this.admitForm.invalid) { this.admitForm.markAllAsTouched(); return; }
    this.saving.set(true);
    const v = this.admitForm.getRawValue();
    this.svc.createAllocation({
      patientId: Number(v.patientId),
      bedId: Number(v.bedId),
      admittedByDoctorId: v.admittedByDoctorId ? Number(v.admittedByDoctorId) : null,
      expectedDischargeDate: v.expectedDischargeDate || null,
      admissionReason: v.admissionReason ?? '',
    }).subscribe({
      next: (res) => {
        this.toast.success(res?.message || 'Patient admitted.');
        this.saving.set(false);
        (window as any).bootstrap.Modal.getOrCreateInstance(this.admitRef.nativeElement).hide();
        this.load();
      },
      error: (e: any) => { this.toast.apiError(e); this.saving.set(false); },
    });
  }

  openDischarge(a: ActiveAllocation) {
    this.dischargeTarget.set(a);
    this.dischargeCheck.set(null);
    this.dischargeError.set(null);
    this.dischargeReason = '';
    this.overridePendingDues = false;
    this.overrideReason = '';
    this.checkingDischarge.set(true);
    (window as any).bootstrap.Modal.getOrCreateInstance(this.dischargeRef.nativeElement).show();

    this.svc.checkDischargeEligibility(a.allocationId).subscribe({
      next: (chk) => {
        this.dischargeCheck.set(chk);
        this.checkingDischarge.set(false);
      },
      error: (e) => {
        this.checkingDischarge.set(false);
        this.dischargeError.set(extractApiError(e) ?? 'Unable to verify patient billing balance.');
      },
    });
  }

  openTransfer(a: ActiveAllocation) {
    this.transferTarget.set(a);
    this.svc.getAvailableBeds().subscribe({
      next: (b) => {
        this.availableBeds.set(b ?? []);
        this.transferForm.reset({
          newBedId: b?.[0]?.bedId ?? null,
          expectedDischargeDate: a.expectedDischargeDate ? a.expectedDischargeDate.split('T')[0] : null,
          transferReason: '',
        });
      },
      error: () => {},
    });
    (window as any).bootstrap.Modal.getOrCreateInstance(this.transferRef.nativeElement).show();
  }

  saveTransfer() {
    const target = this.transferTarget();
    if (!target || this.transferForm.invalid) {
      this.transferForm.markAllAsTouched();
      return;
    }
    const v = this.transferForm.getRawValue();
    this.saving.set(true);
    this.svc.transferPatient(target.allocationId, {
      newBedId: Number(v.newBedId),
      expectedDischargeDate: v.expectedDischargeDate || null,
      transferReason: v.transferReason?.trim() || undefined,
    }).subscribe({
      next: (res) => {
        this.toast.success(res?.message || 'Patient transferred to new bed.');
        this.saving.set(false);
        (window as any).bootstrap.Modal.getOrCreateInstance(this.transferRef.nativeElement).hide();
        this.load();
      },
      error: (e: any) => {
        this.toast.apiError(e);
        this.saving.set(false);
      },
    });
  }

  goToBillingForPatient(patientId: number, openCreateBill = false) {
    (window as any).bootstrap.Modal.getOrCreateInstance(this.dischargeRef.nativeElement).hide();
    this.router.navigate(['/billing'], {
      queryParams: openCreateBill ? { patientId, createBill: 1 } : { patientId },
    });
  }

  saveDischarge() {
    const target = this.dischargeTarget();
    if (!target) return;
    this.dischargeError.set(null);
    this.saving.set(true);
    this.svc.dischargePatient(target.allocationId, {
      dischargeReason: this.dischargeReason,
      overridePendingDues: this.overridePendingDues,
      overrideReason: this.overridePendingDues ? this.overrideReason.trim() : undefined,
    }).subscribe({
      next: (res) => {
        this.toast.success(res?.message || 'Patient discharged.');
        this.saving.set(false);
        (window as any).bootstrap.Modal.getOrCreateInstance(this.dischargeRef.nativeElement).hide();
        this.load();
      },
      error: (e: any) => {
        this.dischargeError.set(extractApiError(e) ?? 'Discharge failed due to pending dues.');
        this.toast.apiError(e);
        this.saving.set(false);
      },
    });
  }
}
