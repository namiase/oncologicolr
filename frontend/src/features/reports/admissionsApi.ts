import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { isAxiosError } from 'axios'
import { api } from '@/lib/api'
import { downloadBlob, fileNameFromDisposition } from '@/lib/download'

/** Un grupo de edad (MA, MAM, HA, HAM) y su tipo de condición. */
export interface AdmissionGroupCounts {
  total: number
  poverty: number
  extremePoverty: number
  notApplicable: number
}

/** Una fila del reporte, en el orden de la hoja en papel. */
export interface AdmissionCounts {
  women: number
  adultWomen: AdmissionGroupCounts
  olderWomen: AdmissionGroupCounts
  men: number
  adultMen: AdmissionGroupCounts
  olderMen: AdmissionGroupCounts
  admissions: number
  /** Todas las mujeres por condición, sin importar la edad (resumen "Condición del mes"). */
  womenConditions: AdmissionGroupCounts
  /** Todos los hombres por condición, sin importar la edad. */
  menConditions: AdmissionGroupCounts
}

export interface AdmissionReportDay {
  /** aaaa-mm-dd */
  date: string
  /** "LUNES 16"; en un reporte de dos meses, "LUNES 16/11". */
  label: string
  counts: AdmissionCounts
}

export interface AdmissionReportWeek {
  days: AdmissionReportDay[]
  total: AdmissionCounts
}

/** Informe al que le falta sexo, fecha de nacimiento o tipo de condición. */
export interface AdmissionReportIncomplete {
  id: string
  medicalRecordNumber: string
  patientName: string
  admissionDate: string
  missing: string[]
  /** El usuario puede abrirlo en Editar (es suyo o es administrador). */
  canEdit: boolean
}

export interface AdmissionReport {
  from: string
  to: string
  /** Meses del reporte: "Diciembre 2026" o "Noviembre – Diciembre 2026" (va sobre "Fecha", como en la hoja). */
  month: string
  /** Los meses si se toman completos ("Noviembre – Diciembre 2026") o "16/11/2026 al 10/12/2026". */
  period: string
  socialWorkerName: string | null
  weeks: AdmissionReportWeek[]
  total: AdmissionCounts
  incomplete: AdmissionReportIncomplete[]
}

export interface AdmissionReportParams {
  from: string
  to: string
  socialWorkerId?: string
}

const BASE = '/reports/admissions'

const toQuery = (params: AdmissionReportParams) => ({
  from: params.from,
  to: params.to,
  socialWorkerId: params.socialWorkerId || undefined,
})

export function useAdmissionReport(params: AdmissionReportParams, enabled: boolean) {
  return useQuery({
    queryKey: ['reports', 'admissions', params],
    queryFn: async ({ signal }) => (await api.get<AdmissionReport>(BASE, { params: toQuery(params), signal })).data,
    placeholderData: keepPreviousData,
    enabled,
  })
}

export type AdmissionReportFormat = 'pdf' | 'xlsx'

/** Descarga el reporte en PDF o Excel con el nombre que propone la API. */
export async function downloadAdmissionReport(params: AdmissionReportParams, format: AdmissionReportFormat) {
  try {
    const response = await api.get<Blob>(`${BASE}/${format}`, { params: toQuery(params), responseType: 'blob' })
    const fallback = `Relacion-por-vulnerabilidad.${format}`
    downloadBlob(response.data, fileNameFromDisposition(response.headers['content-disposition'] as string | undefined, fallback))
  } catch (error) {
    // Con responseType "blob" el error (ProblemDetails) también llega como Blob: se convierte a JSON.
    if (isAxiosError(error) && error.response?.data instanceof Blob) {
      try {
        error.response.data = JSON.parse(await error.response.data.text())
      } catch {
        /* no era JSON: se deja como está */
      }
    }
    throw error
  }
}
