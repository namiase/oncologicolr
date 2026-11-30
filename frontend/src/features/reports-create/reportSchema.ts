import { z } from 'zod'
import type { OtherOption, SearchableOption } from '@/components/ui/SearchableSelect'
import { todayISO } from '@/lib/format'
import type {
  SocialReport,
  SocialReportContact,
  SocialReportContactInput,
  SocialReportPayload,
  SocialReportPhone,
  SocialReportPhoneInput,
} from './reportsApi'

/**
 * Longitudes máximas: garantizan que el PDF quepa en 2 hojas Carta.
 * Copia de SocialReportLimits (backend, Domain/Entities/Reports): si cambia un valor, cambiarlo en ambos lados.
 */
export const LIMITS = {
  medicalRecordNumber: 20,
  names: 60,
  passportNumber: 30,
  birthPlace: 40,
  address: 180,
  /** Localidad donde vive: columna de la relación diaria de casos. */
  locality: 40,
  socialSecurity: 30,
  fullLine: 100,
  workSchedule: 60,
  phoneNumber: 7,
  patientPhones: 4,
  workPhones: 2,
  /** Teléfonos de cada familiar o conocido. */
  contactPhones: 3,
  /** Familiares o conocidos: cada uno ocupa dos líneas de la hoja 1. */
  contacts: 3,
  otherValue: 40,
  otherKinship: 25,
  socioeconomicArea: 1500,
  physicalEnvironmentArea: 1000,
  psychosocialArea: 1000,
  medicalSocialArea: 700,
  referralServices: 250,
  observations: 500,
} as const

/** Valor de una lista cuando se eligió "Otro": el texto va en el campo "…Other". */
export const OTHER = '__other__'
/** En "Profesión u oficio" hay un "Otro" por grupo. */
export const OTHER_PROFESSION = `p:${OTHER}`
export const OTHER_OCCUPATION = `o:${OTHER}`

/** "Otro" de una lista: se escribe el valor nuevo y se agrega a la tabla maestra al guardar. */
export const OTHER_OPTION: OtherOption = {
  value: OTHER,
  label: 'Otros',
  createLabel: (query) => `Agregar «${query}»`,
}

/**
 * Filas de catálogo llamadas solo "Otro"/"Otra": junto a "Otros" serían dos opciones
 * casi iguales, y la del catálogo imprime "Otra" en el PDF sin el valor real. Se ocultan de la
 * lista salvo que sea el valor ya guardado en el informe.
 */
const GENERIC_OTHER = /^otr[oa]s?$/

export const withoutGenericOther = (options: SearchableOption[], current: string | undefined) =>
  options.filter(
    (option) =>
      option.value === current ||
      !GENERIC_OTHER.test(
        option.label
          .normalize('NFD')
          .replace(/[̀-ͯ]/g, '')
          .trim()
          .toLowerCase(),
      ),
  )

/**
 * "Profesión u oficio": un "Otros" por grupo, para saber en qué tabla maestra agregarlo
 * (dos opciones con el mismo texto no se podrían distinguir).
 */
export const JOB_OTHER_OPTIONS: OtherOption[] = [
  { value: OTHER_PROFESSION, label: 'Otra profesión', createLabel: (q) => `Agregar «${q}» como profesión` },
  { value: OTHER_OCCUPATION, label: 'Otro oficio', createLabel: (q) => `Agregar «${q}» como oficio` },
]

/** Fila de teléfono del formulario ('' = vacío; areaCodeId = OTHER si se escribió un código nuevo). */
export interface PhoneRow {
  areaCodeId: string
  areaCodeOther: string
  number: string
}

/** Familiar o conocido: apellidos y nombres, parentesco (OTHER si se escribió uno nuevo) y sus teléfonos. */
export interface ContactRow {
  fullName: string
  kinshipId: string
  kinshipOther: string
  phones: PhoneRow[]
}

export type PhoneListName = 'phones' | 'workPhones' | `contacts.${number}.phones`

/** Valores del formulario: todo es texto ('' = vacío), salvo los teléfonos y los familiares. */
export interface ReportForm {
  medicalRecordNumber: string
  admissionDate: string
  religionId: string
  religionOther: string
  lastNames: string
  firstNames: string
  identityCard: string
  passportNumber: string
  birthPlace: string
  birthCountryId: string
  birthStateId: string
  birthDate: string
  genderId: string
  maritalStatusId: string
  maritalStatusOther: string
  educationLevelId: string
  educationLevelOther: string
  /** "p:<id>" (profesión), "o:<id>" (oficio), o OTHER_PROFESSION / OTHER_OCCUPATION. */
  professionOrOccupation: string
  professionOrOccupationOther: string
  homeAddress: string
  locality: string
  phones: PhoneRow[]
  hasIvss: '' | 'true' | 'false'
  otherSocialSecurity: string
  workplace: string
  workAddress: string
  workPhones: PhoneRow[]
  workSchedule: string
  contactAddress: string
  contacts: ContactRow[]
  socioeconomicArea: string
  physicalEnvironmentArea: string
  psychosocialArea: string
  medicalSocialArea: string
  referralServices: string
  observations: string
  /** Tipo de condición para el reporte de admisiones ('' = sin elegir). */
  conditionType: '' | ConditionType
  /** Trabajadora social tratante, si el usuario no tiene una vinculada ('' = sin elegir). */
  socialWorkerId: string
}

/** Tipo de condición: pobreza, pobreza extrema o no aplica (columnas P, PE y NA del reporte de admisiones). */
export type ConditionType = 'P' | 'PE' | 'NA'

export const CONDITION_TYPES: { value: ConditionType; label: string }[] = [
  { value: 'P', label: 'Pobreza' },
  { value: 'PE', label: 'Pobreza extrema' },
  { value: 'NA', label: 'No aplica' },
]

// ---- Fechas (yyyy-mm-dd, sin zona horaria) ----

export { todayISO }

const parts = (iso: string) => iso.split('-').map(Number) as [number, number, number]

const monthsBetween = (birth: string, at: string) => {
  const [by, bm, bd] = parts(birth)
  const [ay, am, ad] = parts(at)
  return (ay - by) * 12 + (am - bm) - (ad < bd ? 1 : 0)
}

const isDate = (iso: string) => /^\d{4}-\d{2}-\d{2}$/.test(iso)

const toUtcArgs = (iso: string): [number, number, number] => {
  const [y, m, d] = parts(iso)
  return [y, m - 1, d]
}

/** "45 años", "8 meses", "12 días" a la fecha de ingreso. Copia de PatientAge (backend). */
export function describeAge(birth: string, at: string): string | null {
  if (!isDate(birth) || !isDate(at) || birth > at) return null
  const months = monthsBetween(birth, at)
  const years = Math.floor(months / 12)
  if (years >= 1) return years === 1 ? '1 año' : `${years} años`
  if (months >= 1) return months === 1 ? '1 mes' : `${months} meses`
  const days = Math.round((Date.UTC(...toUtcArgs(at)) - Date.UTC(...toUtcArgs(birth))) / 86_400_000)
  return days === 1 ? '1 día' : `${days} días`
}

// ---- Validación ----

const text = (max: number) => z.string().trim().max(max, `Máximo ${max} caracteres.`)
const required = (max: number, message: string) => text(max).min(1, message)
const pattern = (max: number, regex: RegExp, message: string) => text(max).refine((v) => v === '' || regex.test(v), message)

const IDENTITY_CARD = /^[VE]-\d{5,9}$/
const AREA_CODE = /^0\d{3}$/
const identityCard = pattern(15, IDENTITY_CARD, 'Cédula inválida. Ejemplo: V-12345678.')

export const emptyPhone = (): PhoneRow => ({ areaCodeId: '', areaCodeOther: '', number: '' })

export const emptyContact = (): ContactRow => ({ fullName: '', kinshipId: '', kinshipOther: '', phones: [emptyPhone()] })

const isBlankPhone = (row: PhoneRow) => !row.areaCodeId && !row.areaCodeOther.trim() && !row.number

/** Familiar sin ningún dato: no se guarda. */
const isBlankContact = (row: ContactRow) =>
  !row.fullName.trim() && !row.kinshipId && !row.kinshipOther.trim() && row.phones.every(isBlankPhone)

const phoneRow = z
  .object({
    areaCodeId: z.string(),
    areaCodeOther: z.string().trim(),
    number: z.string(),
  })
  .superRefine((row, ctx) => {
    if (isBlankPhone(row)) return
    if (!row.areaCodeId) ctx.addIssue({ code: 'custom', path: ['areaCodeId'], message: 'Elija el código de área.' })
    if (row.areaCodeId === OTHER && !AREA_CODE.test(row.areaCodeOther)) {
      ctx.addIssue({ code: 'custom', path: ['areaCodeOther'], message: 'Código de 4 dígitos que empieza por 0 (p. ej. 0261).' })
    }
    if (!/^\d{7}$/.test(row.number)) ctx.addIssue({ code: 'custom', path: ['number'], message: 'El número tiene 7 dígitos.' })
  })

const phoneList = (max: number) =>
  z.array(phoneRow).refine((rows) => rows.filter((r) => !isBlankPhone(r)).length <= max, `Máximo ${max} teléfonos.`)

const contactRow = z
  .object({
    fullName: text(LIMITS.fullLine),
    kinshipId: z.string(),
    kinshipOther: z.string().trim(),
    phones: phoneList(LIMITS.contactPhones),
  })
  .superRefine((row, ctx) => {
    if (row.kinshipId !== OTHER) return
    if (!row.kinshipOther) ctx.addIssue({ code: 'custom', path: ['kinshipOther'], message: 'Escriba el parentesco.' })
    else if (row.kinshipOther.length > LIMITS.otherKinship) {
      ctx.addIssue({ code: 'custom', path: ['kinshipOther'], message: `Máximo ${LIMITS.otherKinship} caracteres.` })
    }
  })

const contactList = z
  .array(contactRow)
  .refine(
    (rows) => rows.filter((row) => !isBlankContact(row)).length <= LIMITS.contacts,
    `Máximo ${LIMITS.contacts} familiares o conocidos.`,
  )

/** Listas con "Otro": si se eligió, el texto es obligatorio. [campo de la lista, campo del texto, máximo]. */
const CHOICES: [keyof ReportForm, keyof ReportForm, number][] = [
  ['religionId', 'religionOther', LIMITS.otherValue],
  ['maritalStatusId', 'maritalStatusOther', LIMITS.otherValue],
  ['educationLevelId', 'educationLevelOther', LIMITS.otherValue],
  ['professionOrOccupation', 'professionOrOccupationOther', LIMITS.otherValue],
]

export const isOther = (value: string) => value === OTHER || value === OTHER_PROFESSION || value === OTHER_OCCUPATION

export const reportSchema = z
  .object({
    medicalRecordNumber: required(LIMITS.medicalRecordNumber, 'El N° de historia clínica es obligatorio.'),
    admissionDate: z.string().min(1, 'La fecha de ingreso es obligatoria.'),
    religionId: z.string(),
    religionOther: z.string().trim(),
    lastNames: required(LIMITS.names, 'Los apellidos son obligatorios.'),
    firstNames: required(LIMITS.names, 'Los nombres son obligatorios.'),
    identityCard,
    passportNumber: text(LIMITS.passportNumber),
    birthPlace: text(LIMITS.birthPlace),
    birthCountryId: z.string(),
    birthStateId: z.string(),
    // Sexo, fecha de nacimiento y tipo de condición: obligatorios para el reporte de admisiones.
    birthDate: z.string().min(1, 'La fecha de nacimiento es obligatoria.'),
    genderId: z.string().min(1, 'Seleccione el sexo.'),
    maritalStatusId: z.string(),
    maritalStatusOther: z.string().trim(),
    educationLevelId: z.string(),
    educationLevelOther: z.string().trim(),
    professionOrOccupation: z.string(),
    professionOrOccupationOther: z.string().trim(),
    homeAddress: text(LIMITS.address),
    locality: text(LIMITS.locality),
    phones: phoneList(LIMITS.patientPhones),
    hasIvss: z.enum(['', 'true', 'false']),
    otherSocialSecurity: text(LIMITS.socialSecurity),
    workplace: text(LIMITS.fullLine),
    workAddress: text(LIMITS.address),
    workPhones: phoneList(LIMITS.workPhones),
    workSchedule: text(LIMITS.workSchedule),
    contactAddress: text(LIMITS.address),
    contacts: contactList,
    socioeconomicArea: text(LIMITS.socioeconomicArea),
    physicalEnvironmentArea: text(LIMITS.physicalEnvironmentArea),
    psychosocialArea: text(LIMITS.psychosocialArea),
    medicalSocialArea: text(LIMITS.medicalSocialArea),
    referralServices: text(LIMITS.referralServices),
    observations: text(LIMITS.observations),
    conditionType: z.enum(['', 'P', 'PE', 'NA']).refine((value) => value !== '', 'Seleccione el tipo de condición.'),
    socialWorkerId: z.string(),
  })
  .superRefine((form, ctx) => {
    if (form.admissionDate && form.admissionDate > todayISO()) {
      ctx.addIssue({ code: 'custom', path: ['admissionDate'], message: 'La fecha de ingreso no puede ser futura.' })
    }
    if (form.birthDate && form.admissionDate && form.birthDate > form.admissionDate) {
      ctx.addIssue({
        code: 'custom',
        path: ['birthDate'],
        message: 'La fecha de nacimiento debe ser anterior a la fecha de ingreso.',
      })
    }
    for (const [choice, other, max] of CHOICES) {
      if (!isOther(form[choice] as string)) continue
      const value = form[other] as string
      if (!value) ctx.addIssue({ code: 'custom', path: [other], message: 'Escriba el valor nuevo.' })
      else if (value.length > max) ctx.addIssue({ code: 'custom', path: [other], message: `Máximo ${max} caracteres.` })
    }
  })

// ---- Conversión formulario ⇄ API ----

export const emptyReportForm = (): ReportForm => ({
  medicalRecordNumber: '',
  admissionDate: todayISO(),
  religionId: '',
  religionOther: '',
  lastNames: '',
  firstNames: '',
  identityCard: '',
  passportNumber: '',
  birthPlace: '',
  birthCountryId: '',
  birthStateId: '',
  birthDate: '',
  genderId: '',
  maritalStatusId: '',
  maritalStatusOther: '',
  educationLevelId: '',
  educationLevelOther: '',
  professionOrOccupation: '',
  professionOrOccupationOther: '',
  homeAddress: '',
  locality: '',
  phones: [emptyPhone()],
  hasIvss: '',
  otherSocialSecurity: '',
  workplace: '',
  workAddress: '',
  workPhones: [emptyPhone()],
  workSchedule: '',
  contactAddress: '',
  contacts: [emptyContact()],
  socioeconomicArea: '',
  physicalEnvironmentArea: '',
  psychosocialArea: '',
  medicalSocialArea: '',
  referralServices: '',
  observations: '',
  conditionType: '',
  socialWorkerId: '',
})

const yesNo = (value: boolean | null): ReportForm['hasIvss'] => (value === null ? '' : value ? 'true' : 'false')
const fromYesNo = (value: ReportForm['hasIvss']) => (value === '' ? null : value === 'true')
const orNull = (value: string) => (value.trim() === '' ? null : value.trim())

const toPhoneRows = (phones: SocialReportPhone[]): PhoneRow[] =>
  phones.length === 0
    ? [emptyPhone()]
    : phones.map((p) => ({ areaCodeId: p.areaCodeId, areaCodeOther: '', number: p.number }))

const toContactRows = (contacts: SocialReportContact[]): ContactRow[] =>
  contacts.length === 0
    ? [emptyContact()]
    : contacts.map((c) => ({ fullName: c.fullName ?? '', kinshipId: c.kinshipId ?? '', kinshipOther: '', phones: toPhoneRows(c.phones) }))

const toPhoneInputs = (rows: PhoneRow[]): SocialReportPhoneInput[] =>
  rows
    .filter((row) => !isBlankPhone(row))
    .map((row) => ({
      areaCodeId: row.areaCodeId && row.areaCodeId !== OTHER ? row.areaCodeId : null,
      areaCodeOther: row.areaCodeId === OTHER ? orNull(row.areaCodeOther) : null,
      number: row.number,
    }))

const toContactInputs = (rows: ContactRow[]): SocialReportContactInput[] =>
  rows
    .filter((row) => !isBlankContact(row))
    .map((row) => ({
      fullName: orNull(row.fullName),
      kinshipId: row.kinshipId && row.kinshipId !== OTHER ? row.kinshipId : null,
      kinshipOther: row.kinshipId === OTHER ? orNull(row.kinshipOther) : null,
      phones: toPhoneInputs(row.phones),
    }))

/** Id de la lista (null si se eligió "Otro") y texto nuevo (solo si se eligió "Otro"). */
const choice = (value: string, other: string) =>
  isOther(value) ? { id: null, other: orNull(other) } : { id: orNull(value), other: null }

export function toReportForm(report: SocialReport): ReportForm {
  const form = emptyReportForm()
  for (const key of Object.keys(form) as (keyof ReportForm)[]) {
    const value = (report as unknown as Record<string, unknown>)[key]
    if (typeof value === 'string') (form as unknown as Record<string, unknown>)[key] = value
  }
  return {
    ...form,
    hasIvss: yesNo(report.hasIvss),
    professionOrOccupation: report.professionId
      ? `p:${report.professionId}`
      : report.occupationId
        ? `o:${report.occupationId}`
        : '',
    phones: toPhoneRows(report.phones),
    workPhones: toPhoneRows(report.workPhones),
    contacts: toContactRows(report.contacts),
  }
}

export function toPayload(form: ReportForm): SocialReportPayload {
  const religion = choice(form.religionId, form.religionOther)
  const maritalStatus = choice(form.maritalStatusId, form.maritalStatusOther)
  const educationLevel = choice(form.educationLevelId, form.educationLevelOther)
  const job = form.professionOrOccupation
  const jobOther = orNull(form.professionOrOccupationOther)

  return {
    medicalRecordNumber: form.medicalRecordNumber.trim(),
    admissionDate: form.admissionDate,
    religionId: religion.id,
    religionOther: religion.other,
    lastNames: form.lastNames.trim(),
    firstNames: form.firstNames.trim(),
    identityCard: orNull(form.identityCard),
    passportNumber: orNull(form.passportNumber),
    birthPlace: orNull(form.birthPlace),
    birthCountryId: orNull(form.birthCountryId),
    birthStateId: orNull(form.birthStateId),
    birthDate: orNull(form.birthDate),
    genderId: orNull(form.genderId),
    maritalStatusId: maritalStatus.id,
    maritalStatusOther: maritalStatus.other,
    educationLevelId: educationLevel.id,
    educationLevelOther: educationLevel.other,
    professionId: job.startsWith('p:') && job !== OTHER_PROFESSION ? job.slice(2) : null,
    professionOther: job === OTHER_PROFESSION ? jobOther : null,
    occupationId: job.startsWith('o:') && job !== OTHER_OCCUPATION ? job.slice(2) : null,
    occupationOther: job === OTHER_OCCUPATION ? jobOther : null,
    homeAddress: orNull(form.homeAddress),
    locality: orNull(form.locality),
    phones: toPhoneInputs(form.phones),
    hasIvss: fromYesNo(form.hasIvss),
    otherSocialSecurity: orNull(form.otherSocialSecurity),
    workplace: orNull(form.workplace),
    workAddress: orNull(form.workAddress),
    workPhones: toPhoneInputs(form.workPhones),
    workSchedule: orNull(form.workSchedule),
    contactAddress: orNull(form.contactAddress),
    contacts: toContactInputs(form.contacts),
    socioeconomicArea: orNull(form.socioeconomicArea),
    physicalEnvironmentArea: orNull(form.physicalEnvironmentArea),
    psychosocialArea: orNull(form.psychosocialArea),
    medicalSocialArea: orNull(form.medicalSocialArea),
    referralServices: orNull(form.referralServices),
    observations: orNull(form.observations),
    conditionType: form.conditionType || null,
    // Solo la usa la API si el usuario no tiene trabajadora vinculada.
    socialWorkerId: orNull(form.socialWorkerId),
  }
}

/**
 * Campo del formulario al que corresponde un error de la API. Las claves llegan como
 * "contacts[1].phones[2].number" y en el formulario son "contacts.1.phones.2.number".
 */
export function formFieldOf(apiField: string): string {
  const aliases: Record<string, string> = {
    professionId: 'professionOrOccupation',
    occupationId: 'professionOrOccupation',
    professionOther: 'professionOrOccupationOther',
    occupationOther: 'professionOrOccupationOther',
    phones: 'phones.root',
    workPhones: 'workPhones.root',
    contacts: 'contacts.root',
  }
  // La validación automática del API escribe cada tramo en PascalCase ("Contacts[0].KinshipOther").
  const path = apiField
    .replace(/\[(\d+)\]/g, '.$1')
    .split('.')
    .map((segment) => segment.charAt(0).toLowerCase() + segment.slice(1))
    .join('.')
  // "Máximo N teléfonos" de un familiar: va a su lista ("contacts.0.phones.root").
  if (/^contacts\.\d+\.phones$/.test(path)) return `${path}.root`
  return aliases[path] ?? path
}
