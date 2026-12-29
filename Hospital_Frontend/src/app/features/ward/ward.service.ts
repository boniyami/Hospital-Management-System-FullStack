import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/services/api.service';

export type RoomType = 'General' | 'Cabin' | 'ICU' | 'HDU' | 'OperationTheatre' | 'Chamber';
export const ROOM_TYPES: RoomType[] = ['General', 'Cabin', 'ICU', 'HDU', 'OperationTheatre', 'Chamber'];

export type BedStatus = 'Available' | 'Occupied' | 'Maintenance' | 'Reserved';
export const BED_STATUSES: BedStatus[] = ['Available', 'Occupied', 'Maintenance', 'Reserved'];

export type BedAllocationStatus = 'Active' | 'Discharged' | 'Transferred';

export interface RoomOverview {
  roomId: number;
  roomNumber: string;
  roomType: RoomType | string | number;
  floorNumber?: string | null;
  departmentId?: number | null;
  departmentName?: string | null;
  capacity: number;
  dailyChargeAmount?: number | null;
  isActive: boolean;
  totalBeds: number;
  availableBeds: number;
}

export interface Bed {
  bedId: number;
  roomId: number;
  bedNumber: string;
  bedType?: string | null;
  status: BedStatus | string | number;
  dailyChargeAmount?: number | null;
  room?: RoomOverview;
}

export interface RoomDetail extends RoomOverview {
  beds?: Bed[];
}

export interface AvailableBed {
  bedId: number;
  bedNumber: string;
  bedType?: string | null;
  dailyChargeAmount?: number | null;
  roomId: number;
  roomNumber: string;
  roomType: RoomType | string | number;
  floorNumber?: string | null;
  departmentName?: string | null;
}

export interface ActiveAllocation {
  allocationId: number;
  parentAllocationId?: number | null;
  bedId: number;
  bedNumber: string;
  dailyChargeAmount?: number | null;
  roomNumber: string;
  roomType: RoomType | string | number;
  floorNumber?: string | null;
  patientId: number;
  patientCode: string;
  patientName: string;
  admittedByDoctorId?: number | null;
  doctorName?: string | null;
  admissionDate: string;
  expectedDischargeDate?: string | null;
  actualDischargeDate?: string | null;
  admissionReason?: string | null;
  dischargeNotes?: string | null;
  status: BedAllocationStatus | string | number;
  isPaid?: boolean;
  paidAt?: string | null;
  stayDays?: number;
}

export interface BedAllocationDetail {
  allocationId: number;
  bedId: number;
  bed?: Bed;
  patientId: number;
  patient?: any;
  admittedByDoctorId?: number | null;
  admittedByDoctor?: any;
  admissionDate: string;
  expectedDischargeDate?: string | null;
  actualDischargeDate?: string | null;
  admissionReason?: string | null;
  status: BedAllocationStatus | string | number;
  totalDaysStayed?: number | null;
  totalChargeAmount?: number | null;
}

export interface CreateRoomDto {
  roomNumber: string;
  roomType: RoomType | number;
  floorNumber?: string;
  departmentId?: number | null;
  capacity: number;
  dailyChargeAmount: number;
}

export interface UpdateRoomDto {
  roomType: RoomType | number;
  floorNumber?: string;
  departmentId?: number | null;
  capacity: number;
  dailyChargeAmount: number;
  isActive: boolean;
}

export interface CreateBedDto {
  roomId: number;
  bedNumber: string;
  bedType?: string;
  dailyChargeAmount: number;
}

export interface UpdateBedDto {
  bedType?: string;
  dailyChargeAmount: number;
  status: BedStatus | number;
}

export interface CreateAllocationDto {
  bedId: number;
  patientId: number;
  admittedByDoctorId?: number | null;
  expectedDischargeDate?: string | null;
  admissionReason: string;
}

export interface DischargeDto {
  dischargeReason?: string;
  overridePendingDues?: boolean;
  overrideReason?: string;
}

export interface AdmissionSegment {
  allocationId: number;
  parentAllocationId?: number | null;
  bedId: number;
  bedNumber: string;
  roomNumber: string;
  roomType: string;
  admissionDate: string;
  endDate?: string | null;
  totalDays: number;
  dailyRate: number;
  totalCharge: number;
  billedDays: number;
  billedAmount: number;
  paidDays: number;
  paidAmount: number;
  unbilledDays: number;
  unbilledAmount: number;
  status: string;
  settlementStatus: string;
  billCode?: string | null;
  isPaid: boolean;
}

export interface DischargeCheckResponse {
  allocationId: number;
  patientId: number;
  status: string;
  totalDays: number;
  dailyRate: number;
  totalAdmissionCharge: number;
  paidAdmissionCharge: number;
  unpaidAdmissionCharge: number;
  billId?: number | null;
  billCode?: string | null;
  canDischarge: boolean;
  unpaidBillDue: number;
  unbilledChargesDue: number;
  totalRemainingBalance: number;
  unpaidBillCodes: string[];
  unbilledChargeDescriptions: string[];
  segments?: AdmissionSegment[];
}

export interface TransferDto {
  newBedId: number;
  transferReason?: string;
  expectedDischargeDate?: string | null;
}

export interface DepartmentLookup {
  departmentId: number;
  departmentName: string;
  floorNumber?: string;
}

export interface PatientLookup {
  patientId: number;
  patientCode: string;
  firstName: string;
  lastName: string;
  phoneNumber?: string;
}

export interface DoctorLookup {
  doctorId: number;
  doctorCode: string;
  firstName: string;
  lastName: string;
  designation?: string;
  specialization?: string;
}

@Injectable({ providedIn: 'root' })
export class WardService {
  private api = inject(ApiService);

  // ── Rooms ────────────────────────────────────────────────────────
  getRooms(): Observable<RoomOverview[]> {
    return this.api.get<RoomOverview[]>('ward/rooms');
  }

  getRoomById(id: number): Observable<RoomDetail> {
    return this.api.get<RoomDetail>(`ward/rooms/${id}`);
  }

  getRoomsByType(roomType: RoomType | string | number): Observable<RoomOverview[]> {
    return this.api.get<RoomOverview[]>(`ward/rooms/type/${roomType}`);
  }

  getRoomsByDepartment(departmentId: number): Observable<RoomOverview[]> {
    return this.api.get<RoomOverview[]>(`ward/rooms/department/${departmentId}`);
  }

  createRoom(dto: CreateRoomDto): Observable<{ roomId: number; message: string }> {
    return this.api.post<{ roomId: number; message: string }>('ward/rooms', dto);
  }

  updateRoom(id: number, dto: UpdateRoomDto): Observable<{ message: string }> {
    return this.api.put<{ message: string }>(`ward/rooms/${id}`, dto);
  }

  // ── Beds ─────────────────────────────────────────────────────────
  getAvailableBeds(): Observable<AvailableBed[]> {
    return this.api.get<AvailableBed[]>('ward/beds/available');
  }

  getBedById(id: number): Observable<Bed> {
    return this.api.get<Bed>(`ward/beds/${id}`);
  }

  getBedsByRoom(roomId: number): Observable<Bed[]> {
    return this.api.get<Bed[]>(`ward/beds/room/${roomId}`);
  }

  getBedsByStatus(status: BedStatus | string | number): Observable<Bed[]> {
    return this.api.get<Bed[]>(`ward/beds/status/${status}`);
  }

  createBed(dto: CreateBedDto): Observable<{ bedId: number; message: string }> {
    return this.api.post<{ bedId: number; message: string }>('ward/beds', dto);
  }

  updateBed(id: number, dto: UpdateBedDto): Observable<{ message: string }> {
    return this.api.put<{ message: string }>(`ward/beds/${id}`, dto);
  }

  deleteBed(id: number): Observable<{ message: string }> {
    return this.api.delete<{ message: string }>(`ward/beds/${id}`);
  }

  // ── Allocations / Inpatients ─────────────────────────────────────
  getActiveAllocations(): Observable<ActiveAllocation[]> {
    return this.api.get<ActiveAllocation[]>('ward/allocations/active');
  }

  getAllocationById(id: number): Observable<BedAllocationDetail> {
    return this.api.get<BedAllocationDetail>(`ward/allocations/${id}`);
  }

  getAllocationsByPatient(patientId: number): Observable<BedAllocationDetail[]> {
    return this.api.get<BedAllocationDetail[]>(`ward/allocations/patient/${patientId}`);
  }

  createAllocation(dto: CreateAllocationDto): Observable<{
    allocationId: number;
    dailyRate?: number;
    estimatedDays?: number;
    estimatedCharge?: number;
    message: string;
  }> {
    return this.api.post<{
      allocationId: number;
      dailyRate?: number;
      estimatedDays?: number;
      estimatedCharge?: number;
      message: string;
    }>('ward/allocations', dto);
  }

  checkDischargeEligibility(id: number): Observable<DischargeCheckResponse> {
    return this.api.get<DischargeCheckResponse>(`ward/allocations/${id}/discharge-check`);
  }

  dischargePatient(id: number, dto: DischargeDto): Observable<{ message: string; totalDays?: number; totalAdmissionCharge?: number }> {
    return this.api.put<{ message: string; totalDays?: number; totalAdmissionCharge?: number }>(`ward/allocations/${id}/discharge`, dto);
  }

  transferPatient(id: number, dto: TransferDto): Observable<{
    allocationId: number;
    previousAllocationId?: number;
    previousSegmentDays?: number;
    previousSegmentCharge?: number;
    newDailyRate?: number;
    message: string;
  }> {
    return this.api.put<{
      allocationId: number;
      previousAllocationId?: number;
      previousSegmentDays?: number;
      previousSegmentCharge?: number;
      newDailyRate?: number;
      message: string;
    }>(`ward/allocations/${id}/transfer`, dto);
  }

  // ── Lookups ──────────────────────────────────────────────────────
  getDepartments(): Observable<DepartmentLookup[]> {
    return this.api.get<DepartmentLookup[]>('department');
  }

  getPatients(): Observable<PatientLookup[]> {
    return this.api.get<PatientLookup[]>('patient');
  }

  getDoctors(): Observable<DoctorLookup[]> {
    return this.api.get<DoctorLookup[]>('doctor/available');
  }
}
