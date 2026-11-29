import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { isAxiosError } from 'axios'
import { api } from '@/lib/api'
import { downloadBlob, fileNameFromDisposition } from '@/lib/download'

/** Un caso atendido: una entrevista con fecha de ingreso en el día. */
export interface DailyCase {
  id: string
  medicalRecordNumber: string
  patientName: string
  /** Años cumplidos, solo el número ("63"); a los menores de un año, "8 meses". Null sin fecha de nacimiento. */
  age: string | null
  locality: string | null
  sex: 'F' | 'M' | null
  /** Adulto (18 a 54 años) o adulto mayor (55 o más); null si es menor o falta la edad. */
  ageGroup: 'adult' | 'older' | null
  /** Tipo de condición (para contar). */
  conditionType: 'P' | 'PE' | 'NA' | null
  /** El mismo con su nombre ("Pobreza extrema"): va en la columna "Graffar estrato". */
  conditionName: string | null
  /** El usuario puede abrirlo en Editar (es suyo o es administrador). */
  canEdit: boolean
}

export interface DailyCasesReport {
  /** aaaa-mm-dd */
  date: string
  /** "Lunes 16 de noviembre de 2026" */
  dateLabel: string
  socialWorkerName: string | null
  cases: DailyCase[]
}

export interface DailyCasesParams {
  date: string
  socialWorkerId?: string
}

export type DailyCasesFormat = 'pdf' | 'xlsx'

const BASE = '/reports/daily-cases'

const toQuery = (params: DailyCasesParams) => ({ date: params.date, socialWorkerId: params.socialWorkerId || undefined })

export function useDailyCases(params: DailyCasesParams, enabled: boolean) {
  return useQuery({
    queryKey: ['reports', 'daily-cases', params],
    queryFn: async ({ signal }) => (await api.get<DailyCasesReport>(BASE, { params: toQuery(params), signal })).data,
    placeholderData: keepPreviousData,
    enabled,
  })
}

/** Descarga la relación en PDF (Carta vertical) o Excel con el nombre que propone la API. */
export async function downloadDailyCases(params: DailyCasesParams, format: DailyCasesFormat) {
  try {
    const response = await api.get<Blob>(`${BASE}/${format}`, { params: toQuery(params), responseType: 'blob' })
    downloadBlob(
      response.data,
      fileNameFromDisposition(response.headers['content-disposition'] as string | undefined, `Relacion-diaria-admision.${format}`),
    )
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
