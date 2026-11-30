import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { isAxiosError } from 'axios'
import { toast } from 'sonner'
import { api } from '@/lib/api'
import { downloadBlob, fileNameFromDisposition } from '@/lib/download'
import { getErrorMessage } from '@/lib/errors'
import type { PagedResult } from '@/types/api'

/** Teléfono guardado: código de área + número. */
export interface SocialReportPhone {
  areaCodeId: string
  /** Código de área, p. ej. "0414". */
  areaCode: string
  number: string
}

/** Teléfono a guardar: código de la tabla maestra o uno nuevo escrito en "Otro". */
export interface SocialReportPhoneInput {
  areaCodeId: string | null
  areaCodeOther: string | null
  number: string
}

/** Familiar o conocido guardado: apellidos y nombres, parentesco y sus teléfonos. */
export interface SocialReportContact {
  fullName: string | null
  kinshipId: string | null
  kinship: string | null
  phones: SocialReportPhone[]
}

/** Familiar a guardar: el parentesco de la tabla maestra o uno nuevo escrito en "Otros". */
export interface SocialReportContactInput {
  fullName: string | null
  kinshipId: string | null
  kinshipOther: string | null
  phones: SocialReportPhoneInput[]
}

/** Informe completo tal como lo devuelve la API (para editarlo). */
export interface SocialReport {
  id: string
  medicalRecordNumber: string
  /** yyyy-mm-dd */
  admissionDate: string
  religionId: string | null
  lastNames: string
  firstNames: string
  identityCard: string | null
  passportNumber: string | null
  birthPlace: string | null
  birthCountryId: string | null
  birthStateId: string | null
  birthDate: string | null
  genderId: string | null
  maritalStatusId: string | null
  educationLevelId: string | null
  professionId: string | null
  occupationId: string | null
  homeAddress: string | null
  /** Localidad donde vive (ciudad o sector): va en la relación diaria de casos. */
  locality: string | null
  phones: SocialReportPhone[]
  hasIvss: boolean | null
  otherSocialSecurity: string | null
  workplace: string | null
  workAddress: string | null
  workPhones: SocialReportPhone[]
  workSchedule: string | null
  contactAddress: string | null
  contacts: SocialReportContact[]
  socioeconomicArea: string | null
  physicalEnvironmentArea: string | null
  psychosocialArea: string | null
  medicalSocialArea: string | null
  referralServices: string | null
  observations: string | null
  /** P (pobreza), PE (pobreza extrema) o NA (no aplica); null en informes anteriores a este dato. */
  conditionType: 'P' | 'PE' | 'NA' | null
  /** Trabajadora vinculada al usuario que creó el informe (puede faltar si lo creó un administrador). */
  socialWorkerId: string | null
  socialWorkerName: string | null
  createdAt: string
  createdBy: string
  updatedAt: string | null
  updatedBy: string | null
}

/**
 * Datos que se envían al crear o editar. Los "…Other" son valores nuevos para la tabla maestra.
 * socialWorkerId: la trabajadora elegida, si el usuario no tiene una vinculada (si la tiene, se ignora).
 */
export type SocialReportPayload = Omit<
  SocialReport,
  | 'id'
  | 'socialWorkerName'
  | 'createdAt'
  | 'createdBy'
  | 'updatedAt'
  | 'updatedBy'
  | 'phones'
  | 'workPhones'
  | 'contacts'
> & {
  religionOther: string | null
  maritalStatusOther: string | null
  educationLevelOther: string | null
  professionOther: string | null
  occupationOther: string | null
  phones: SocialReportPhoneInput[]
  workPhones: SocialReportPhoneInput[]
  contacts: SocialReportContactInput[]
}

export interface SocialReportListItem {
  id: string
  medicalRecordNumber: string
  patientName: string
  identityCard: string | null
  admissionDate: string
  socialWorkerId: string | null
  socialWorkerName: string | null
  createdAt: string
  updatedAt: string | null
}

export interface SocialWorkerSummary {
  id: string
  fullName: string
  identityCard: string
  antsRegistrationNumber: string
  socialWorkersAssociation: string
}

export interface SocialReportContext {
  /** Trabajadora social vinculada al usuario: se asigna sola a los informes que crea. */
  socialWorker: SocialWorkerSummary | null
  /** Administrador: elige quién firma al descargar el PDF y ve todos los informes. */
  canChooseSocialWorker: boolean
}

/** Una vez que se guardó el informe: cuándo, quién y qué campos cambió. */
export interface SocialReportChange {
  id: string
  /** Fecha y hora (UTC, ISO). */
  at: string
  action: 'created' | 'updated'
  username: string
  userFullName: string
  /** Vacío: guardó sin cambios. null: guardado anterior al historial (no se sabe qué cambió). */
  changedFields: string[] | null
}

export interface ReportListParams {
  search: string
  page: number
  pageSize: number
  /** Rango de fecha de ingreso (aaaa-mm-dd); vacío = sin límite. */
  admissionFrom?: string
  admissionTo?: string
  /** Fecha de creación: desde este instante (incluido) y antes de este otro (ISO, el inicio del día en la hora local). */
  createdFrom?: string
  createdTo?: string
}

const BASE = '/social-reports'

export const reportsApi = {
  context: async () => (await api.get<SocialReportContext>(`${BASE}/context`)).data,
  get: async (id: string) => (await api.get<SocialReport>(`${BASE}/${id}`)).data,
  create: async (payload: SocialReportPayload) => (await api.post<SocialReport>(BASE, payload)).data,
  update: async (id: string, payload: SocialReportPayload) => (await api.put<SocialReport>(`${BASE}/${id}`, payload)).data,
  history: async (id: string) => (await api.get<SocialReportChange[]>(`${BASE}/${id}/history`)).data,

  /**
   * Descarga el PDF (2 hojas Carta) con el nombre que propone la API. signerId: otra trabajadora
   * para la firma (solo la aplica la API si el usuario es administrador).
   */
  downloadPdf: async (id: string, signerId?: string) => {
    try {
      const response = await api.get<Blob>(`${BASE}/${id}/pdf`, {
        responseType: 'blob',
        params: signerId ? { socialWorkerId: signerId } : undefined,
      })
      const fileName = fileNameFromDisposition(response.headers['content-disposition'] as string | undefined, 'Entrevista.pdf')
      downloadBlob(response.data, fileName)
    } catch (error) {
      throw await withJsonProblem(error)
    }
  },
}

/** Descarga el PDF y avisa si falla. Devuelve si se descargó. */
export async function downloadReportPdf(id: string, signerId?: string, failurePrefix = 'No se pudo descargar el PDF.') {
  try {
    await reportsApi.downloadPdf(id, signerId)
    return true
  } catch (error) {
    toast.error(`${failurePrefix} ${getErrorMessage(error, '')}`.trim())
    return false
  }
}

/** Con responseType "blob" el error (ProblemDetails) también llega como Blob: se convierte a JSON. */
async function withJsonProblem(error: unknown) {
  if (isAxiosError(error) && error.response?.data instanceof Blob) {
    try {
      error.response.data = JSON.parse(await error.response.data.text())
    } catch {
      /* no era JSON: se deja como está */
    }
  }
  return error
}

export function useReportContext() {
  return useQuery({ queryKey: ['social-reports', 'context'], queryFn: reportsApi.context, staleTime: 5 * 60_000 })
}

export function useReportList(params: ReportListParams) {
  return useQuery({
    queryKey: ['social-reports', 'list', params],
    queryFn: async ({ signal }) =>
      (
        await api.get<PagedResult<SocialReportListItem>>(BASE, {
          params: {
            ...params,
            search: params.search || undefined,
            admissionFrom: params.admissionFrom || undefined,
            admissionTo: params.admissionTo || undefined,
            createdFrom: params.createdFrom || undefined,
            createdTo: params.createdTo || undefined,
          },
          signal,
        })
      ).data,
    placeholderData: keepPreviousData,
  })
}

/** Historial de guardados de un informe (se pide al abrir la ventana de historial). */
export function useReportHistory(id: string, enabled: boolean) {
  return useQuery({
    queryKey: ['social-reports', 'history', id],
    queryFn: () => reportsApi.history(id),
    enabled,
  })
}
