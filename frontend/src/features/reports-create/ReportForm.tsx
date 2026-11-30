import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { Controller, get, useForm, useWatch, type Control, type Path, type Resolver } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { useBlocker } from 'react-router'
import { ArrowLeft, ArrowRight, History, Save, TriangleAlert } from 'lucide-react'
import { toast } from 'sonner'
import { useLookup } from '@/components/crud/useCrudResource'
import { Button } from '@/components/ui/Button'
import { Field } from '@/components/ui/Field'
import { Input } from '@/components/ui/Input'
import { Modal } from '@/components/ui/Modal'
import type { SearchableOption } from '@/components/ui/SearchableSelect'
import { describedBy } from '@/components/ui/fieldStyles'
import { getErrorMessage, getFieldErrors } from '@/lib/errors'
import { applyTextCase, sentenceCase, type TextCase } from '@/lib/textCase'
import { useAuthStore } from '@/stores/authStore'
import type { LookupItem } from '@/types/api'
import { ChoiceField, ConditionTypeField, ContactListField, PhoneListField, SelectField } from './ReportFields'
import { IdentityCardInput } from '@/components/ui/IdentityCardInput'
import { CountedTextarea, Section } from './ReportInputs'
import { ReportProgress } from './ReportProgress'
import {
  describeAge,
  emptyReportForm,
  formFieldOf,
  JOB_OTHER_OPTIONS,
  LIMITS,
  OTHER,
  reportSchema,
  todayISO,
  toPayload,
  toReportForm,
  type ContactRow,
  type PhoneRow,
  type ReportForm as ReportFormValues,
} from './reportSchema'
import { reportsApi, type SocialReport, type SocialReportContext } from './reportsApi'
import { errorPathsByStep, fieldsToRecheck, LAST_STEP, missingFieldMessage, REPORT_STEPS, stepOfField, stepStates } from './reportSteps'
import { ReportSummary } from './ReportSummary'

type FieldName = Path<ReportFormValues>

interface ReportFormProps {
  mode: 'create' | 'edit'
  context: SocialReportContext
  /** Informe a editar (modo edición). */
  initial?: SocialReport
  onSaved: (report: SocialReport) => void | Promise<void>
}

const toOptions = (items: LookupItem[] | undefined): SearchableOption[] =>
  (items ?? []).map((item) => ({ value: item.id, label: item.name, keywords: item.code ?? undefined }))

/** Estados con el mismo nombre en varios países: se distinguen por el padre si hace falta. */
const YES_NO: SearchableOption[] = [
  { value: 'true', label: 'Sí' },
  { value: 'false', label: 'No' },
]

// ---- Borrador en la pestaña (sessionStorage) ----
// Protege la entrevista si la sesión se cierra por inactividad. Se guarda por usuario y
// se borra al guardar el informe o al descartarlo.

const draftKey = (userId: string | undefined) => (userId ? `ts:report-draft:v2:${userId}` : null)

/** Campos que se llenan solos: si solo cambian estos, no hay nada que recuperar. */
const AUTO_FIELDS = new Set<string>(['admissionDate', 'birthCountryId'])

const filled = (value: unknown): boolean =>
  typeof value === 'string'
    ? value.trim() !== ''
    : Array.isArray(value)
      ? value.some((row) => Object.values(row as object).some(filled))
      : false

const hasContent = (values: ReportFormValues) => Object.entries(values).some(([key, value]) => !AUTO_FIELDS.has(key) && filled(value))

function readDraft(key: string | null): ReportFormValues | null {
  if (!key) return null
  try {
    const raw = sessionStorage.getItem(key)
    if (!raw) return null
    // Solo los campos que tiene hoy el formulario: un borrador de antes puede traer campos que ya no existen.
    const saved = JSON.parse(raw) as Record<string, unknown>
    const draft = emptyReportForm()
    for (const field of Object.keys(draft)) {
      if (field in saved) (draft as unknown as Record<string, unknown>)[field] = saved[field]
    }
    return hasContent(draft) ? draft : null
  } catch {
    return null
  }
}

function writeDraft(key: string | null, values: ReportFormValues) {
  if (!key) return
  try {
    if (hasContent(values)) sessionStorage.setItem(key, JSON.stringify(values))
    else sessionStorage.removeItem(key)
  } catch {
    /* sin almacenamiento disponible: el formulario funciona igual, sin borrador */
  }
}

function clearDraft(key: string | null) {
  if (!key) return
  try {
    sessionStorage.removeItem(key)
  } catch {
    /* nada que limpiar */
  }
}

// ---------------------------------------------------------------------------------------

export function ReportForm({ mode, context, initial, onSaved }: ReportFormProps) {
  const userId = useAuthStore((s) => s.user?.id)
  const storageKey = mode === 'create' ? draftKey(userId) : null
  const [restoredDraft, setRestoredDraft] = useState(() => readDraft(storageKey))
  const isAdministrator = context.canChooseSocialWorker
  // Sin trabajadora vinculada, el usuario elige en el formulario la que atiende el caso y firma
  // (obligatoria salvo para un administrador, que puede elegir la firma al ver el informe).
  const choosesWorker = !context.socialWorker
  const workerRequired = choosesWorker && !isAdministrator
  const schema = useMemo(
    () =>
      workerRequired
        ? reportSchema.superRefine((form, ctx) => {
            if (!form.socialWorkerId) {
              ctx.addIssue({ code: 'custom', path: ['socialWorkerId'], message: 'Elija la trabajadora social tratante.' })
            }
          })
        : reportSchema,
    [workerRequired],
  )

  const countries = useLookup('/catalogs/countries/lookup')
  const socialWorkers = useLookup(choosesWorker ? '/social-workers/lookup' : undefined)
  const venezuelaId = countries.data?.find((c) => c.code === 'VE')?.id

  const defaults = (): ReportFormValues => {
    if (initial) return toReportForm(initial)
    const base = emptyReportForm()
    if (venezuelaId) base.birthCountryId = venezuelaId // la mayoría de los pacientes nació en Venezuela
    return base
  }

  const {
    register,
    control,
    handleSubmit,
    setError,
    setValue,
    getValues,
    reset,
    subscribe,
    trigger,
    setFocus,
    getFieldState,
    formState: { errors, isSubmitting, isDirty },
  } = useForm<ReportFormValues>({
    resolver: zodResolver(schema) as unknown as Resolver<ReportFormValues>,
    defaultValues: restoredDraft ?? defaults(),
  })

  // ---- Pasos ----
  // Al editar, todos los pasos ya tienen datos: se pueden revisar en cualquier orden.
  // focus: campo con error al que llevar el foco cuando se muestre el paso (null = el paso entero).
  const [view, setView] = useState<{ step: number; focus: string | null }>({ step: 0, focus: null })
  const step = view.step
  const [furthest, setFurthest] = useState(mode === 'edit' ? LAST_STEP : 0)
  const stepRef = useRef<HTMLDivElement>(null)
  const [draftSaved, setDraftSaved] = useState(Boolean(restoredDraft))

  // Al editar no hay borrador: si se sale del informe con cambios sin guardar (Volver, el menú,
  // cerrar o recargar la pestaña), se pregunta antes de perderlos. El cierre de sesión pasa siempre.
  const unsavedChanges = mode === 'edit' && isDirty && !isSubmitting
  const leaveBlocker = useBlocker(
    ({ currentLocation, nextLocation }) =>
      unsavedChanges && nextLocation.pathname !== currentLocation.pathname && nextLocation.pathname !== '/login',
  )
  useEffect(() => {
    if (!unsavedChanges) return
    const warn = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', warn)
    return () => window.removeEventListener('beforeunload', warn)
  }, [unsavedChanges])

  // Guarda el borrador poco después de cada cambio, sin volver a dibujar el formulario.
  useEffect(() => {
    if (!storageKey) return
    let timer: ReturnType<typeof setTimeout> | undefined
    const unsubscribe = subscribe({
      formState: { values: true },
      callback: ({ values }) => {
        clearTimeout(timer)
        timer = setTimeout(() => {
          writeDraft(storageKey, values)
          setDraftSaved(hasContent(values))
        }, 600)
      },
    })
    return () => {
      clearTimeout(timer)
      unsubscribe()
    }
  }, [storageKey, subscribe])

  // Al escribir en un campo marcado con error (p. ej. un obligatorio vacío tras "Siguiente"), se
  // vuelve a revisar en el momento: el error desaparece en cuanto el dato es válido. Los campos que
  // no tenían error no se marcan mientras se escriben.
  useEffect(
    () =>
      subscribe({
        formState: { values: true },
        callback: ({ name }) => {
          if (!name) return
          const withErrors = fieldsToRecheck(name).filter((field) => getFieldState(field as FieldName).invalid)
          if (withErrors.length > 0) void trigger(withErrors as FieldName[])
        },
      }),
    [subscribe, getFieldState, trigger],
  )

  // Al cambiar de paso: arriba de la página, foco en el paso (o en el campo con error pendiente).
  const mounted = useRef(false)
  useEffect(() => {
    if (!mounted.current) {
      mounted.current = true
      return
    }
    if (view.focus) {
      setFocus(view.focus as FieldName)
    } else {
      stepRef.current?.focus({ preventScroll: true })
      window.scrollTo({ top: 0, behavior: 'smooth' })
    }
  }, [view, setFocus])

  const showStep = (next: number, focusField?: string | null) => {
    setFurthest((value) => Math.max(value, next))
    setView({ step: next, focus: focusField ?? null })
  }

  /** Ir a otro paso desde la barra o desde Editar: se marcan los errores del paso que se deja, sin impedir el cambio. */
  const goTo = (next: number) => {
    if (next === step) return
    void trigger(REPORT_STEPS[step]!.fields as FieldName[])
    showStep(next)
  }

  /** Siguiente: solo avanza si el paso actual no tiene errores. */
  const goNext = async () => {
    const valid = await trigger(REPORT_STEPS[step]!.fields as FieldName[], { shouldFocus: true })
    if (valid) showStep(step + 1)
  }

  /**
   * Al guardar con datos faltantes o con error: dice cuál falta y en qué paso, lleva a ese paso y
   * pone el cursor en el campo.
   */
  const showFirstError = (fieldErrors: object) => {
    const paths = errorPathsByStep(fieldErrors)
    toast.error(missingFieldMessage(paths))
    const path = paths[0]
    if (!path) return
    const target = stepOfField(path)
    if (target === step) setFocus(path as FieldName)
    else showStep(target, path)
  }

  const discardDraft = () => {
    clearDraft(storageKey)
    setRestoredDraft(null)
    reset(defaults())
  }

  // ---- Catálogos ----
  const countryId = useWatch({ control, name: 'birthCountryId' })
  const religions = useLookup('/catalogs/religions/lookup')
  const genders = useLookup('/catalogs/genders/lookup')
  const maritalStatuses = useLookup('/catalogs/marital-statuses/lookup')
  const educationLevels = useLookup('/catalogs/education-levels/lookup')
  const professions = useLookup('/catalogs/professions/lookup')
  const occupations = useLookup('/catalogs/occupations/lookup')
  const kinships = useLookup('/catalogs/kinships/lookup')
  const areaCodes = useLookup('/catalogs/area-codes/lookup')
  const states = useLookup(countryId ? '/catalogs/states/lookup' : undefined, countryId || undefined)

  // Venezuela preseleccionada en un informe nuevo (los países pueden llegar después de montar).
  useEffect(() => {
    if (mode === 'create' && venezuelaId && !getValues('birthCountryId')) setValue('birthCountryId', venezuelaId)
  }, [mode, venezuelaId, getValues, setValue])

  const professionOptions: SearchableOption[] = [
    ...(professions.data ?? []).map((p) => ({ value: `p:${p.id}`, label: p.name, group: 'Profesiones' })),
    ...(occupations.data ?? []).map((o) => ({ value: `o:${o.id}`, label: o.name, group: 'Oficios' })),
  ]
  // El código de área se ve solo ("0414"); en la lista, con su operadora o ciudad.
  const areaCodeOptions: SearchableOption[] = (areaCodes.data ?? []).map((a) => ({
    value: a.id,
    label: a.name,
    short: a.code ?? a.name,
    keywords: a.code ?? undefined,
  }))
  const kinshipOptions = toOptions(kinships.data)

  // ---- Envío ----
  const submit = handleSubmit(
    async (values) => {
      try {
        const payload = toPayload(values)
        const saved = initial ? await reportsApi.update(initial.id, payload) : await reportsApi.create(payload)
        clearDraft(storageKey)
        setRestoredDraft(null)
        await onSaved(saved)
      } catch (error) {
        const known = new Set(Object.keys(emptyReportForm()))
        const fieldErrors = Object.entries(getFieldErrors(error))
          .map(([name, message]) => [formFieldOf(name), message] as const)
          .filter(([name]) => known.has(name.split('.')[0]!))
        fieldErrors.forEach(([name, message]) => setError(name as FieldName, { type: 'server', message }))
        if (fieldErrors.length > 0) {
          // Mismo aviso que con los errores del formulario: qué campo, en qué paso, y el cursor ahí.
          showFirstError(Object.fromEntries(fieldErrors.map(([name, message]) => [name, { message }])))
        } else {
          setError('root.server', { type: 'server', message: getErrorMessage(error) })
          toast.error(getErrorMessage(error))
        }
      }
    },
    (fieldErrors) => showFirstError(fieldErrors),
  )

  // ---- Resumen ----
  const phoneLabel = (row: PhoneRow) => {
    if (!row?.number) return ''
    const code = row.areaCodeId === OTHER ? row.areaCodeOther : (areaCodeOptions.find((o) => o.value === row.areaCodeId)?.short ?? '')
    return `${code ? `${code}-` : ''}${row.number}`
  }
  /** "Pérez, Rosa (Madre)"; '' si el familiar no tiene nombre ni parentesco. */
  const contactLabel = (contact: ContactRow) => {
    const kinship = contact.kinshipId === OTHER ? contact.kinshipOther : kinshipOptions.find((o) => o.value === contact.kinshipId)?.label
    return [contact.fullName?.trim(), kinship ? `(${kinship})` : ''].filter(Boolean).join(' ')
  }
  const chosenWorkerId = useWatch({ control, name: 'socialWorkerId' })
  const activeWorkers = toOptions(socialWorkers.data)
  // La del informe sigue en la lista aunque ya esté inactiva (la búsqueda solo trae las activas).
  const socialWorkerOptions =
    initial?.socialWorkerId && initial.socialWorkerName && !activeWorkers.some((o) => o.value === initial.socialWorkerId)
      ? [{ value: initial.socialWorkerId, label: initial.socialWorkerName }, ...activeWorkers]
      : activeWorkers
  const keepsReportWorker = Boolean(initial) && context.socialWorker?.id !== initial?.socialWorkerId
  const signer = choosesWorker
    ? (socialWorkerOptions.find((o) => o.value === chosenWorkerId)?.label ?? null)
    : ((keepsReportWorker ? initial?.socialWorkerName : context.socialWorker?.fullName) ?? null)
  const progress = stepStates(
    step,
    furthest,
    REPORT_STEPS.map((s) => s.fields.some((field) => Boolean(get(errors, field)))),
  )

  // ---- Ayudantes de campos ----
  const errorOf = (name: FieldName) => (get(errors, name) as { message?: string } | undefined)?.message
  const id = (name: FieldName) => `rf-${name}`

  const text = (
    name: FieldName,
    label: string,
    maxLength: number,
    props: { className?: string; required?: boolean; placeholder?: string; type?: string; max?: string; textCase?: TextCase } = {},
  ) => {
    const error = errorOf(name)
    const registration = register(name)
    return (
      <Field id={id(name)} label={label} required={props.required} error={error} className={props.className}>
        <Input
          id={id(name)}
          type={props.type ?? 'text'}
          maxLength={maxLength}
          placeholder={props.placeholder}
          max={props.max}
          invalid={Boolean(error)}
          aria-required={props.required || undefined}
          aria-describedby={describedBy(id(name), error)}
          {...registration}
          // Al salir del campo, la mayúscula inicial (nombres: cada palabra; textos: la primera letra).
          onBlur={(event) => {
            if (props.textCase) {
              const fixed = applyTextCase(event.target.value, props.textCase)
              if (fixed !== event.target.value) setValue(name, fixed as never, { shouldDirty: true })
            }
            return registration.onBlur(event)
          }}
        />
      </Field>
    )
  }

  const select = (
    name: FieldName,
    label: string,
    options: SearchableOption[],
    props: {
      className?: string
      loading?: boolean
      placeholder?: string
      disabled?: boolean
      required?: boolean
      searchable?: boolean
      onValueChange?: () => void
    } = {},
  ) => (
    <SelectField
      control={control}
      name={name}
      label={label}
      options={options}
      error={errorOf(name)}
      required={props.required}
      className={props.className}
      disabled={props.disabled}
      loading={props.loading}
      placeholder={props.placeholder}
      onValueChange={props.onValueChange}
      searchable={props.searchable}
    />
  )

  /** Lista de tabla maestra con opción "Otro" (el valor nuevo se agrega a la tabla). */
  const choice = (
    name: FieldName,
    otherName: FieldName,
    label: string,
    options: SearchableOption[],
    props: { className?: string; loading?: boolean; otherMax?: number; others?: typeof JOB_OTHER_OPTIONS } = {},
  ) => (
    <ChoiceField
      control={control}
      name={name}
      otherName={otherName}
      label={label}
      options={options}
      others={props.others}
      otherMax={props.otherMax ?? LIMITS.otherValue}
      error={errorOf(name)}
      otherError={errorOf(otherName)}
      className={props.className}
      loading={props.loading}
    />
  )

  const composite = (name: FieldName, label: string, Component: typeof IdentityCardInput, className?: string, hint?: string) => {
    const error = errorOf(name)
    return (
      <Field id={id(name)} label={label} error={error} hint={hint} className={className}>
        <Controller
          control={control}
          name={name}
          render={({ field }) => (
            <Component
              id={id(name)}
              value={field.value as string}
              onChange={field.onChange}
              onBlur={field.onBlur}
              invalid={Boolean(error)}
              describedBy={describedBy(id(name), error, hint)}
            />
          )}
        />
      </Field>
    )
  }

  const longText = (name: FieldName, label: string, maxLength: number, rows: number, hint?: string) => {
    const error = errorOf(name)
    const counterId = `${id(name)}-counter`
    return (
      <Field id={id(name)} label={label} error={error} hint={hint} className="sm:col-span-2 lg:col-span-6">
        <Controller
          control={control}
          name={name}
          render={({ field }) => (
            <CountedTextarea
              id={id(name)}
              rows={rows}
              maxLength={maxLength}
              counterId={counterId}
              value={field.value as string}
              onChange={field.onChange}
              onBlur={() => {
                // Al salir del campo, la primera letra en mayúscula.
                const fixed = sentenceCase(field.value as string)
                if (fixed !== field.value) field.onChange(fixed)
                field.onBlur()
              }}
              ref={field.ref}
              invalid={Boolean(error)}
              aria-describedby={[describedBy(id(name), error, hint), counterId].filter(Boolean).join(' ')}
            />
          )}
        />
      </Field>
    )
  }

  const rootError = errors.root?.server?.message

  return (
    <form onSubmit={submit} noValidate className="space-y-5">
      {restoredDraft && (
        <Notice icon={<History className="size-4" />} tone="info">
          Se recuperó un borrador sin guardar de esta sesión.{' '}
          <button type="button" className="font-semibold underline underline-offset-2" onClick={discardDraft}>
            Descartar borrador
          </button>
        </Notice>
      )}
      {rootError && (
        <Notice icon={<TriangleAlert className="size-4" />} tone="danger">
          {rootError}
        </Notice>
      )}

      <ReportProgress states={progress} onSelect={goTo} />

      <div className="grid items-start gap-5 xl:grid-cols-[minmax(0,1fr)_20rem]">
        {/* Solo se muestra el paso actual; los valores de los demás pasos se conservan en el formulario. */}
        <div
          ref={stepRef}
          tabIndex={-1}
          aria-label={`Paso ${step + 1} de ${REPORT_STEPS.length}: ${REPORT_STEPS[step]!.title}`}
          className="min-w-0 space-y-5 outline-none"
        >
          {step === 0 && (
            <Section number={1} title="Identificación del paciente" description="Hoja 1 del formulario.">
              {text('medicalRecordNumber', 'Historia clínica Nº', LIMITS.medicalRecordNumber, { required: true, className: 'lg:col-span-2' })}
              {text('admissionDate', 'Fecha de ingreso', 10, { required: true, type: 'date', max: todayISO(), className: 'lg:col-span-2' })}
              {choice('religionId', 'religionOther', 'Religión', toOptions(religions.data), {
                loading: religions.isPending,
                className: 'lg:col-span-2',
              })}

              {text('lastNames', 'Apellidos', LIMITS.names, { required: true, className: 'lg:col-span-3', textCase: 'name' })}
              {text('firstNames', 'Nombres', LIMITS.names, { required: true, className: 'lg:col-span-3', textCase: 'name' })}

              {composite('identityCard', 'Cédula de identidad', IdentityCardInput, 'lg:col-span-3')}
              {text('passportNumber', 'Nº de pasaporte', LIMITS.passportNumber, { className: 'lg:col-span-3' })}

              {text('birthPlace', 'Lugar de nacimiento', LIMITS.birthPlace, {
                className: 'lg:col-span-2',
                placeholder: 'Ciudad o localidad',
                textCase: 'sentence',
              })}
              {select('birthCountryId', 'País', toOptions(countries.data), {
                loading: countries.isPending,
                className: 'lg:col-span-2',
                onValueChange: () => setValue('birthStateId', ''),
              })}
              {select('birthStateId', 'Estado', toOptions(states.data), {
                loading: Boolean(countryId) && states.isPending,
                disabled: !countryId,
                placeholder: countryId ? 'Seleccione…' : 'Elija primero el país',
                className: 'lg:col-span-2',
              })}
              {text('birthDate', 'Fecha de nacimiento', 10, { required: true, type: 'date', max: todayISO(), className: 'lg:col-span-2' })}
              <AgeField control={control} />
              {/* Con buscador: al escribir "f" o "m" se filtra y Enter elige. */}
              {select('genderId', 'Sexo', toOptions(genders.data), {
                required: true,
                searchable: true,
                loading: genders.isPending,
                className: 'lg:col-span-2',
              })}

              {choice('maritalStatusId', 'maritalStatusOther', 'Estado civil', toOptions(maritalStatuses.data), {
                loading: maritalStatuses.isPending,
                className: 'lg:col-span-2',
              })}
              {choice('educationLevelId', 'educationLevelOther', 'Grado de instrucción', toOptions(educationLevels.data), {
                loading: educationLevels.isPending,
                className: 'lg:col-span-2',
              })}
              {choice('professionOrOccupation', 'professionOrOccupationOther', 'Profesión u oficio', professionOptions, {
                loading: professions.isPending || occupations.isPending,
                others: JOB_OTHER_OPTIONS,
                className: 'lg:col-span-2',
              })}

              {text('homeAddress', 'Dirección de habitación', LIMITS.address, { className: 'sm:col-span-2 lg:col-span-4', textCase: 'sentence' })}
              {text('locality', 'Localidad', LIMITS.locality, {
                className: 'sm:col-span-2 lg:col-span-2',
                placeholder: 'Ciudad o sector',
                textCase: 'sentence',
              })}
              <PhoneListField
                control={control}
                errors={errors}
                name="phones"
                label="Teléfonos"
                max={LIMITS.patientPhones}
                areaCodes={areaCodeOptions}
                loading={areaCodes.isPending}
              />
            </Section>
          )}

          {step === 1 && (
            <>
              <Section number={2} title="Seguridad social">
                {/* Dos columnas: con el resumen al lado, una sola columna corta "Sin indicar". */}
                {select('hasIvss', 'IVSS', YES_NO, { className: 'lg:col-span-2', placeholder: 'Sin indicar' })}
                {text('otherSocialSecurity', 'Otros', LIMITS.socialSecurity, { className: 'lg:col-span-4', textCase: 'sentence' })}
              </Section>

              <Section number={3} title="Trabajo">
                {text('workplace', 'Lugar de trabajo', LIMITS.fullLine, { className: 'sm:col-span-2 lg:col-span-4', textCase: 'sentence' })}
                {text('workSchedule', 'Horario', LIMITS.workSchedule, { className: 'lg:col-span-2', textCase: 'sentence' })}
                {text('workAddress', 'Dirección del trabajo', LIMITS.address, { className: 'sm:col-span-2 lg:col-span-6', textCase: 'sentence' })}
                <PhoneListField
                  control={control}
                  errors={errors}
                  name="workPhones"
                  label="Teléfonos del trabajo"
                  max={LIMITS.workPhones}
                  areaCodes={areaCodeOptions}
                  loading={areaCodes.isPending}
                />
              </Section>
            </>
          )}

          {step === 2 && (
            <Section number={4} title="Familiares o conocidos" description="En el Distrito Capital o en su localidad.">
              {text('contactAddress', 'Dirección', LIMITS.address, { className: 'sm:col-span-2 lg:col-span-6', textCase: 'sentence' })}
              <ContactListField
                control={control}
                errors={errors}
                areaCodes={areaCodeOptions}
                kinships={kinshipOptions}
                areaCodesLoading={areaCodes.isPending}
                kinshipsLoading={kinships.isPending}
              />
            </Section>
          )}

          {step === 3 && (
            <>
              <Section
                number={5}
                title="Evaluación social"
                description="Hoja 2 del formulario. El contador indica el espacio disponible en el informe impreso."
              >
                {longText('socioeconomicArea', 'Área socioeconómica', LIMITS.socioeconomicArea, 7)}
                {longText('physicalEnvironmentArea', 'Área físico ambiental', LIMITS.physicalEnvironmentArea, 5)}
                {longText('psychosocialArea', 'Área psicosocial', LIMITS.psychosocialArea, 5)}
                {longText('medicalSocialArea', 'Área médico social', LIMITS.medicalSocialArea, 4)}
              </Section>

              <Section number={6} title="Servicios y observaciones">
                {longText('referralServices', 'Servicios a que refieren', LIMITS.referralServices, 2)}
                {longText('observations', 'Observaciones', LIMITS.observations, 3)}
              </Section>

              {/* De último: el tipo de condición se sabe al terminar la entrevista. */}
              <Section number={7} title="Tipo de condición" description="Se elige al terminar la entrevista.">
                <ConditionTypeField control={control} error={errorOf('conditionType')} />
              </Section>

              <Section number={8} title="Trabajador(a) social tratante" description={signerDescription(context, initial)}>
                {choosesWorker ? (
                  // Sin trabajadora vinculada: se elige entre las registradas.
                  select('socialWorkerId', 'Trabajadora social que atiende el caso', socialWorkerOptions, {
                    required: workerRequired,
                    searchable: true,
                    loading: socialWorkers.isPending,
                    placeholder: isAdministrator ? 'Sin asignar' : 'Seleccione…',
                    className: 'sm:col-span-2 lg:col-span-4',
                  })
                ) : (
                  <SignerSummary context={context} initial={initial} />
                )}
              </Section>
            </>
          )}
        </div>

        <aside className="sticky top-20 hidden xl:block" aria-label="Resumen del informe">
          <ReportSummary
            control={control}
            states={progress}
            onEdit={goTo}
            phoneLabel={phoneLabel}
            contactLabel={contactLabel}
            signer={signer}
            signerRequired={workerRequired}
          />
        </aside>
      </div>

      <div className="sticky bottom-0 z-10 -mx-4 flex flex-wrap items-center justify-end gap-2 border-t border-slate-200 bg-surface/95 px-4 py-3 backdrop-blur sm:-mx-6 sm:px-6">
        <p className="mr-auto hidden items-center gap-2 text-xs text-slate-500 sm:flex">
          {mode === 'create' && draftSaved && (
            <>
              <span className="size-2 rounded-full bg-emerald-500" aria-hidden />
              Borrador guardado
            </>
          )}
        </p>
        {step > 0 && (
          <Button variant="secondary" icon={<ArrowLeft className="size-4" />} onClick={() => goTo(step - 1)}>
            Anterior
          </Button>
        )}
        {step < LAST_STEP && (
          <Button variant={mode === 'edit' ? 'secondary' : 'primary'} className="flex-1 sm:flex-none" onClick={() => void goNext()}>
            Siguiente<span className="hidden sm:inline">: {REPORT_STEPS[step + 1]!.title}</span>
            <ArrowRight className="size-4" aria-hidden />
          </Button>
        )}
        {(step === LAST_STEP || mode === 'edit') && (
          <Button
            type="submit"
            size="lg"
            loading={isSubmitting}
            icon={<Save className="size-4" />}
            className="w-full sm:w-auto"
          >
            {mode === 'create' ? 'Guardar y ver informe' : 'Guardar cambios y ver informe'}
          </Button>
        )}
      </div>

      {leaveBlocker.state === 'blocked' && (
        <Modal
          open
          onClose={() => leaveBlocker.reset()}
          title="Cambios sin guardar"
          description="Modificó el informe y todavía no guardó. Si sale ahora, esos cambios se pierden."
          size="sm"
          footer={
            <>
              <Button variant="danger" onClick={() => leaveBlocker.proceed()}>
                Salir sin guardar
              </Button>
              <Button onClick={() => leaveBlocker.reset()}>Seguir editando</Button>
            </>
          }
        >
          <p className="text-sm text-slate-600">
            Para guardarlos, use <strong className="font-semibold">Guardar cambios y ver informe</strong>.
          </p>
        </Modal>
      )}
    </form>
  )
}

/** Edad calculada a la fecha de ingreso. */
function AgeField({ control }: { control: Control<ReportFormValues> }) {
  const [birthDate, admissionDate] = useWatch({ control, name: ['birthDate', 'admissionDate'] })
  const age = describeAge(birthDate, admissionDate)

  return (
    <Field id="rf-age" label="Edad" hint="Se calcula con la fecha de nacimiento." className="lg:col-span-2">
      {/* Fondo hundido y sin sombra: se lee como dato calculado, no como campo para escribir. */}
      <Input
        id="rf-age"
        value={age ?? ''}
        placeholder="—"
        readOnly
        tabIndex={-1}
        aria-describedby="rf-age-hint"
        className="cursor-default bg-slate-50 shadow-none"
      />
    </Field>
  )
}

/** Una sola indicación por caso, según el usuario tenga o no trabajadora vinculada. */
function signerDescription(context: SocialReportContext, initial?: SocialReport) {
  if (!context.socialWorker) {
    return context.canChooseSocialWorker
      ? 'Su usuario no tiene trabajadora social vinculada: elija quién firma. Si la deja sin asignar, se elige al ver el informe.'
      : 'Su usuario no tiene trabajadora social vinculada: elija quién atiende el caso y firma el informe.'
  }
  if (!context.canChooseSocialWorker) return 'Firma el informe impreso: es la vinculada a su usuario.'
  const keepsReportWorker = initial && context.socialWorker.id !== initial.socialWorkerId
  const shown = keepsReportWorker ? initial.socialWorkerName : context.socialWorker.fullName
  return shown ? 'Al ver el informe puede elegir otra trabajadora social para la firma.' : undefined
}

function SignerSummary({ context, initial }: { context: SocialReportContext; initial?: SocialReport }) {
  const worker = context.socialWorker
  const full = 'sm:col-span-2 lg:col-span-6'

  // Al editar se muestra la del informe (no cambia aunque la edite otra persona).
  if (initial && worker?.id !== initial.socialWorkerId) {
    return initial.socialWorkerName ? (
      <p className={`text-sm font-semibold text-slate-900 ${full}`}>{initial.socialWorkerName}</p>
    ) : (
      <p className={`text-sm text-slate-500 ${full}`}>Sin trabajadora asignada: se elige al ver el informe.</p>
    )
  }
  // Sin trabajadora vinculada no se llega aquí: el formulario muestra la lista para elegirla.
  if (!worker) return null
  return (
    <dl className={`grid gap-x-6 gap-y-3 text-sm sm:grid-cols-2 lg:grid-cols-4 ${full}`}>
      <Detail label="Nombre" value={worker.fullName} />
      <Detail label="C.I." value={worker.identityCard} />
      <Detail label="Nº de registro ANTS" value={worker.antsRegistrationNumber} />
      <Detail label="Colegio de TS" value={worker.socialWorkersAssociation} />
    </dl>
  )
}

function Detail({ label, value }: { label: string; value: string }) {
  return (
    <div>
      <dt className="text-xs font-semibold text-slate-500">{label}</dt>
      <dd className="mt-0.5 font-medium text-slate-900">{value}</dd>
    </div>
  )
}

const noticeTones = {
  info: 'bg-brand-50 text-brand-800 ring-brand-200 dark:bg-brand-500/10 dark:text-brand-200 dark:ring-brand-500/30',
  warning: 'bg-amber-50 text-amber-900 ring-amber-200 dark:bg-amber-500/10 dark:text-amber-200 dark:ring-amber-500/30',
  danger: 'bg-red-50 text-red-700 ring-red-200 dark:bg-red-500/10 dark:text-red-300 dark:ring-red-500/30',
}

function Notice({ icon, tone, children }: { icon: ReactNode; tone: keyof typeof noticeTones; children: ReactNode }) {
  return (
    <div role={tone === 'info' ? 'status' : 'alert'} className={`flex items-start gap-2.5 rounded-xl px-4 py-3 text-sm ring-1 ${noticeTones[tone]}`}>
      <span className="mt-0.5 shrink-0" aria-hidden>
        {icon}
      </span>
      <p>{children}</p>
    </div>
  )
}
