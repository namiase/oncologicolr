import { useState } from 'react'
import { Link } from 'react-router'
import { ChevronLeft, ChevronRight, FileDown, FileSpreadsheet } from 'lucide-react'
import { toast } from 'sonner'
import { useLookup } from '@/components/crud/useCrudResource'
import { Button } from '@/components/ui/Button'
import { Card, PageHeader, Spinner } from '@/components/ui/Feedback'
import { Field } from '@/components/ui/Field'
import { Input } from '@/components/ui/Input'
import { SearchableSelect } from '@/components/ui/SearchableSelect'
import { usePermissions } from '@/features/auth/usePermissions'
import { cn } from '@/lib/cn'
import { getErrorMessage } from '@/lib/errors'
import { useReportContext } from '@/features/reports-create/reportsApi'
import { MenuCodes } from '@/types/api'
import { ADULT_AGES, OLDER_AGES, WeekTable } from './AdmissionsTable'
import {
  downloadAdmissionReport,
  useAdmissionReport,
  type AdmissionGroupCounts,
  type AdmissionReport,
  type AdmissionReportFormat,
  type AdmissionReportWeek,
} from './admissionsApi'

const MONTHS = ['enero', 'febrero', 'marzo', 'abril', 'mayo', 'junio', 'julio', 'agosto', 'septiembre', 'octubre', 'noviembre', 'diciembre']

/** Meses de calendario que puede tomar el reporte: el de la fecha inicial y el siguiente (igual que la API). */
const MAX_MONTHS = 2

const pad = (n: number) => String(n).padStart(2, '0')
const iso = (date: Date) => `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`
const parts = (value: string) => value.split('-').map(Number) as [number, number, number]

/** Primer y último día del mes de una fecha, corrido `offset` meses. */
const monthRange = (base: Date, offset = 0) => ({
  from: iso(new Date(base.getFullYear(), base.getMonth() + offset, 1)),
  to: iso(new Date(base.getFullYear(), base.getMonth() + offset + 1, 0)),
})

/** Último día del mes de una fecha aaaa-mm-dd, corrido `offset` meses. */
const endOfMonth = (value: string, offset = 0) => {
  const [y, m] = parts(value)
  return iso(new Date(y, m + offset, 0))
}

/** "2026-11" de "2026-11-16". */
const monthOf = (value: string) => value.slice(0, 7)

/** Meses de calendario que toca el rango: 1 si las dos fechas son del mismo mes, 2 si la final es del siguiente… */
const monthsSpanned = (from: string, to: string) => {
  const [fy, fm] = parts(from)
  const [ty, tm] = parts(to)
  return (ty - fy) * 12 + tm - fm + 1
}

const monthName = (value: string) => {
  const name = MONTHS[parts(value)[1] - 1] ?? ''
  return `${name.charAt(0).toUpperCase()}${name.slice(1)}`
}

/** "Noviembre 2026", "Noviembre – Diciembre 2026" o "Diciembre 2026 – Enero 2027". */
const rangeLabel = (from: string, to: string) => {
  const [fy] = parts(from)
  if (!to || monthOf(from) === monthOf(to) || to < from) return `${monthName(from)} ${fy}`
  const [ty] = parts(to)
  return fy === ty ? `${monthName(from)} – ${monthName(to)} ${ty}` : `${monthName(from)} ${fy} – ${monthName(to)} ${ty}`
}

/** El reporte toma dos meses (las fechas de cada día llevan su mes). */
const spansTwoMonths = (report: AdmissionReport) => monthOf(report.from) !== monthOf(report.to)

const formatDate = (value: string) => {
  const [y, m, d] = value.split('-')
  return `${d}/${m}/${y}`
}

const dayOf = (value: string) => parts(value)[2]

/** Condición del mes de todos (mujeres + hombres). */
const sumConditions = (a: AdmissionGroupCounts, b: AdmissionGroupCounts) => ({
  poverty: a.poverty + b.poverty,
  extremePoverty: a.extremePoverty + b.extremePoverty,
  notApplicable: a.notApplicable + b.notApplicable,
})

/**
 * Relación por vulnerabilidad: admisiones por género y edad (la hoja mensual de Trabajo Social), armada con las
 * entrevistas preliminares. Toma un mes o, como máximo, dos (p. ej., del 16 de noviembre al 10 de
 * diciembre). A la izquierda el resumen y las semanas; a la derecha las fechas, la condición por
 * género, los informes por completar y las descargas.
 */
export function ReportsPage() {
  const [initial] = useState(() => monthRange(new Date()))
  const [from, setFrom] = useState(initial.from)
  const [to, setTo] = useState(initial.to)
  // Cualquier usuario consulta el suyo o el de cualquier trabajadora social. Por defecto, el de la
  // trabajadora vinculada al usuario; '' = todas.
  const context = useReportContext()
  const [chosenWorker, setChosenWorker] = useState<string | null>(null)
  const workerId = chosenWorker ?? context.data?.socialWorker?.id ?? ''
  const [downloading, setDownloading] = useState<AdmissionReportFormat | null>(null)

  // Como máximo dos meses: la fecha final va en el mes de la inicial o en el siguiente.
  const rangeError = !from || !to
    ? 'Indique las dos fechas.'
    : to < from
      ? 'Debe ser igual o posterior a la fecha inicial.'
      : monthsSpanned(from, to) > MAX_MONTHS
        ? 'Como máximo dos meses: la fecha final debe ser del mismo mes o del siguiente.'
        : null
  const params = { from, to, socialWorkerId: workerId || undefined }
  // Se espera a saber la trabajadora del usuario, para no pedir primero el de todas.
  const report = useAdmissionReport(params, !rangeError && !context.isPending)
  const data = report.data

  const download = async (format: AdmissionReportFormat) => {
    setDownloading(format)
    try {
      await downloadAdmissionReport(params, format)
    } catch (error) {
      toast.error(`No se pudo descargar el reporte. ${getErrorMessage(error, '')}`.trim())
    } finally {
      setDownloading(null)
    }
  }

  return (
    <>
      <PageHeader
        title="Relación por vulnerabilidad"
        description="Admisiones de un mes (o de hasta dos) por género, edad y tipo de condición."
      />
      <div className="grid items-start gap-5 xl:grid-cols-[minmax(0,1fr)_19rem]">
        <div className={cn('min-w-0 space-y-4', report.isPlaceholderData && 'opacity-60')}>
          {report.isPending && !rangeError ? (
            <Card>
              <Spinner className="p-10" />
            </Card>
          ) : report.isError ? (
            <Card className="p-4 text-sm text-red-600 dark:text-red-400">{getErrorMessage(report.error)}</Card>
          ) : data ? (
            <>
              <SummaryStrip report={data} />
              <WeeksList key={`${data.from}|${data.to}`} report={data} />
            </>
          ) : (
            <Card className="p-4 text-sm text-slate-500">Elija las fechas para ver el reporte.</Card>
          )}
        </div>

        <ReportPanel
          from={from}
          to={to}
          rangeError={rangeError}
          workerId={workerId}
          report={data}
          downloading={downloading}
          onRange={(nextFrom, nextTo) => {
            setFrom(nextFrom)
            setTo(nextTo)
          }}
          onWorker={setChosenWorker}
          onDownload={(format) => void download(format)}
        />
      </div>
    </>
  )
}

// ---------------------------------------------------------------------------------------------
// Resumen: admisiones del mes (o del período de dos meses) y mujeres · hombres
// ---------------------------------------------------------------------------------------------

/** Línea con las admisiones de cada día del reporte (decorativa: el número va al lado). */
function Sparkline({ values }: { values: number[] }) {
  if (values.length < 2) return null
  const max = Math.max(1, ...values)
  const width = (values.length - 1) * 10
  const points = values.map((value, index) => `${index * 10},${30 - (value / max) * 26}`).join(' ')
  return (
    <svg viewBox={`0 0 ${width} 32`} preserveAspectRatio="none" className="h-9 min-w-0 flex-1" aria-hidden>
      <polyline points={points} fill="none" className="stroke-brand-600" strokeWidth="2" vectorEffect="non-scaling-stroke" />
    </svg>
  )
}

function SummaryStrip({ report }: { report: AdmissionReport }) {
  const { women, men, admissions } = report.total
  const known = women + men
  const womenPct = known ? Math.round((women / known) * 100) : 0
  const perDay = report.weeks.flatMap((week) => week.days.map((day) => day.counts.admissions))

  return (
    <Card className="grid sm:grid-cols-2">
      <div className="px-5 py-4">
        <p className="text-[13px] font-semibold text-slate-500">
          {spansTwoMonths(report) ? 'Admisiones del período' : 'Admisiones del mes'}
        </p>
        <div className="flex items-center gap-4">
          <p className="text-3xl font-extrabold tracking-tight text-slate-900 tabular-nums">{admissions}</p>
          <Sparkline values={perDay} />
        </div>
      </div>
      <div className="border-t border-slate-100 px-5 py-4 sm:border-t-0 sm:border-l">
        <p className="text-[13px] font-semibold text-slate-500">Mujeres · Hombres</p>
        <p className="text-3xl font-extrabold tracking-tight text-slate-900 tabular-nums">
          {women}
          <span className="mx-1 text-sm font-semibold tracking-normal text-slate-500">mujeres</span>·{' '}
          {men}
          <span className="ml-1 text-sm font-semibold tracking-normal text-slate-500">hombres</span>
        </p>
        <div className="mt-2.5 flex h-2 overflow-hidden rounded-full bg-slate-100" aria-hidden>
          <span className="bg-brand-600" style={{ width: `${womenPct}%` }} />
          <span className="flex-1 bg-slate-400" />
        </div>
        {known > 0 && (
          <p className="mt-1.5 flex gap-4 text-xs text-slate-500">
            <span className="inline-flex items-center gap-1.5">
              <span className="size-2 rounded-xs bg-brand-600" aria-hidden />
              Mujeres {womenPct}%
            </span>
            <span className="inline-flex items-center gap-1.5">
              <span className="size-2 rounded-xs bg-slate-400" aria-hidden />
              Hombres {100 - womenPct}%
            </span>
          </p>
        )}
      </div>
    </Card>
  )
}

// ---------------------------------------------------------------------------------------------
// Semanas plegables y total general
// ---------------------------------------------------------------------------------------------

/** Semana abierta al entrar: la de hoy si está en el reporte; si no, la primera. */
function defaultOpenWeek(weeks: AdmissionReportWeek[]) {
  const today = iso(new Date())
  const index = weeks.findIndex((week) => {
    const first = week.days[0]?.date
    const last = week.days.at(-1)?.date
    return first !== undefined && last !== undefined && first <= today && today <= last
  })
  return Math.max(0, index)
}

/** "del 16 al 22 de noviembre" o, si la semana cruza de un mes al otro, "del 30 de noviembre al 6 de diciembre". */
const weekRange = (week: AdmissionReportWeek) => {
  const first = week.days[0]?.date
  const last = week.days.at(-1)?.date
  if (!first || !last) return ''
  const month = (value: string) => MONTHS[parts(value)[1] - 1] ?? ''
  if (first === last) return `el ${dayOf(first)} de ${month(first)}`
  return monthOf(first) === monthOf(last)
    ? `del ${dayOf(first)} al ${dayOf(last)} de ${month(last)}`
    : `del ${dayOf(first)} de ${month(first)} al ${dayOf(last)} de ${month(last)}`
}

/** Días de la semana para su botón: "16–22" o, en un reporte de dos meses, "16–22 nov" y "30 nov–6 dic". */
const weekDays = (week: AdmissionReportWeek, withMonth: boolean) => {
  const first = week.days[0]?.date
  const last = week.days.at(-1)?.date
  if (!first || !last) return ''
  const day = (value: string, month: boolean) => (month ? `${dayOf(value)} ${MONTHS[parts(value)[1] - 1]?.slice(0, 3)}` : `${dayOf(value)}`)
  if (first === last) return day(first, withMonth)
  const crosses = monthOf(first) !== monthOf(last)
  return `${day(first, crosses)}–${day(last, withMonth)}`
}

const extremePoverty = (week: AdmissionReportWeek) =>
  week.total.womenConditions.extremePoverty + week.total.menConditions.extremePoverty

function WeeksList({ report }: { report: AdmissionReport }) {
  const [open, setOpen] = useState(() => new Set([defaultOpenWeek(report.weeks)]))
  const twoMonths = spansTwoMonths(report)
  const all = report.weeks.length
  const toggle = (index: number) =>
    setOpen((current) => {
      const next = new Set(current)
      if (next.has(index)) next.delete(index)
      else next.add(index)
      return next
    })
  const conditions = sumConditions(report.total.womenConditions, report.total.menConditions)

  if (all === 0) {
    return <Card className="p-6 text-sm text-slate-500">No hay días con ingresos en estas fechas.</Card>
  }

  const chip = (label: string, active: boolean, onClick: () => void) => (
    <button
      key={label}
      type="button"
      aria-pressed={active}
      onClick={onClick}
      className={cn(
        'min-h-11 rounded-full px-3.5 text-[13px] font-semibold ring-1 transition-colors ring-inset lg:min-h-8',
        active
          ? 'bg-brand-50 text-brand-800 ring-brand-200 dark:bg-brand-500/15 dark:text-brand-200 dark:ring-brand-500/30'
          : 'bg-surface text-slate-700 ring-slate-200 hover:bg-hover',
      )}
    >
      {label}
    </button>
  )

  return (
    <>
      <div className="flex flex-wrap gap-1.5" role="group" aria-label="Semanas a mostrar">
        {chip(twoMonths ? 'Todo el período' : 'Todo el mes', open.size === all, () =>
          setOpen(new Set(report.weeks.map((_, index) => index))),
        )}
        {report.weeks.map((week, index) =>
          chip(`Semana ${index + 1} · ${weekDays(week, twoMonths)}`, open.size === 1 && open.has(index) && all > 1, () =>
            setOpen(new Set([index])),
          ),
        )}
      </div>

      {report.weeks.map((week, index) => {
        const expanded = open.has(index)
        const panelId = `admissions-week-${index}`
        const title = `Semana ${index + 1}`
        return (
          <Card key={week.days[0]?.date ?? index} className="overflow-hidden">
            <button
              type="button"
              aria-expanded={expanded}
              aria-controls={panelId}
              onClick={() => toggle(index)}
              className="flex min-h-12 w-full flex-wrap items-center gap-x-3 gap-y-1 px-4 py-2.5 text-left text-sm hover:bg-hover/60"
            >
              <span className="grid size-6 shrink-0 place-items-center rounded-md bg-slate-100 text-slate-600" aria-hidden>
                <ChevronRight className={cn('size-4 transition-transform', expanded && 'rotate-90')} />
              </span>
              <span className="font-bold text-slate-900">{title}</span>
              <span className="text-slate-500">{weekRange(week)}</span>
              {!expanded && (
                <span className="flex gap-3 text-[13px] text-slate-500">
                  <span>
                    Mujeres <b className="text-slate-900 tabular-nums">{week.total.women}</b>
                  </span>
                  <span>
                    Hombres <b className="text-slate-900 tabular-nums">{week.total.men}</b>
                  </span>
                  <span>
                    PE <b className="text-slate-900 tabular-nums">{extremePoverty(week)}</b>
                  </span>
                </span>
              )}
              <span className="ml-auto font-semibold text-slate-700 tabular-nums">
                {week.total.admissions} {week.total.admissions === 1 ? 'admisión' : 'admisiones'}
              </span>
            </button>
            {expanded && (
              <div id={panelId} className="border-t border-slate-200">
                <WeekTable month={report.month} week={week} caption={`${title}, ${weekRange(week)}`} />
              </div>
            )}
          </Card>
        )
      })}

      <div className="flex flex-wrap items-center gap-x-5 gap-y-1 rounded-2xl bg-slate-200/70 px-4 py-3 text-sm text-slate-700 dark:bg-slate-800">
        <span className="mr-auto font-extrabold text-slate-900">TOTAL GENERAL</span>
        {(
          [
            ['Mujeres', report.total.women],
            ['Hombres', report.total.men],
            ['P', conditions.poverty],
            ['PE', conditions.extremePoverty],
            ['NA', conditions.notApplicable],
            ['Admisiones', report.total.admissions],
          ] as const
        ).map(([label, value]) => (
          <span key={label}>
            {label} <b className="font-extrabold text-slate-900 tabular-nums">{value}</b>
          </span>
        ))}
      </div>

      <div className="space-y-1 px-1 text-xs text-slate-500">
        <p>
          <b className="font-semibold text-slate-600">MA</b> mujer adulta ({ADULT_AGES} años) ·{' '}
          <b className="font-semibold text-slate-600">MAM</b> mujer adulta mayor ({OLDER_AGES} años) ·{' '}
          <b className="font-semibold text-slate-600">HA</b> hombre adulto ({ADULT_AGES} años) ·{' '}
          <b className="font-semibold text-slate-600">HAM</b> hombre adulto mayor ({OLDER_AGES} años). Edad a la fecha de
          ingreso. Los menores de 18 años cuentan en el total de su género y en Admisión.
        </p>
        <p>Viernes y fines de semana aparecen solo si hubo ingresos.</p>
      </div>
    </>
  )
}

// ---------------------------------------------------------------------------------------------
// Panel derecho: fechas, condición por género, pendientes y descargas
// ---------------------------------------------------------------------------------------------

interface ReportPanelProps {
  from: string
  to: string
  rangeError: string | null
  workerId: string
  report: AdmissionReport | undefined
  downloading: AdmissionReportFormat | null
  onRange: (from: string, to: string) => void
  onWorker: (id: string) => void
  onDownload: (format: AdmissionReportFormat) => void
}

function ReportPanel({ from, to, rangeError, workerId, report, downloading, onRange, onWorker, onDownload }: ReportPanelProps) {
  const socialWorkers = useLookup('/social-workers/lookup')
  const { canUpdate } = usePermissions(MenuCodes.CreateReport)
  /** Mes anterior o siguiente, completo (desde el mes de la fecha inicial, o el de hoy si está vacía). */
  const step = (offset: number) => {
    const base = from ? new Date(parts(from)[0], parts(from)[1] - 1, 1) : new Date()
    const range = monthRange(base, offset)
    onRange(range.from, range.to)
  }
  /** Al cambiar la fecha inicial, la final pasa al fin de ese mes si queda antes o a más de dos meses. */
  const changeFrom = (value: string) =>
    onRange(value, value && (!to || to < value || monthsSpanned(value, to) > MAX_MONTHS) ? endOfMonth(value) : to)
  const incomplete = report?.incomplete ?? []

  return (
    <Card className="order-first overflow-hidden xl:sticky xl:top-20 xl:order-none">
      <div className="space-y-3 border-b border-slate-100 p-4">
        <div className="flex items-center justify-between gap-2">
          <Button variant="secondary" size="icon" aria-label="Mes anterior" onClick={() => step(-1)}>
            <ChevronLeft className="size-4" />
          </Button>
          <p className="min-w-0 text-center text-base leading-snug font-extrabold text-balance text-slate-900" aria-live="polite">
            {from ? rangeLabel(from, to) : 'Elija el mes'}
          </p>
          <Button variant="secondary" size="icon" aria-label="Mes siguiente" onClick={() => step(1)}>
            <ChevronRight className="size-4" />
          </Button>
        </div>
        <div className="grid grid-cols-2 gap-2">
          <Field id="admissions-from" label="Desde">
            <Input id="admissions-from" type="date" value={from} required onChange={(e) => changeFrom(e.target.value)} />
          </Field>
          <Field id="admissions-to" label="Hasta">
            <Input
              id="admissions-to"
              type="date"
              value={to}
              min={from || undefined}
              max={from ? endOfMonth(from, MAX_MONTHS - 1) : undefined}
              required
              invalid={Boolean(rangeError)}
              aria-describedby={rangeError ? 'admissions-range-error' : undefined}
              onChange={(e) => onRange(from, e.target.value)}
            />
          </Field>
        </div>
        {rangeError && (
          <p id="admissions-range-error" role="alert" className="text-xs font-medium text-red-600 dark:text-red-400">
            {rangeError}
          </p>
        )}
        <Field id="admissions-worker" label="Trabajadora social">
          <SearchableSelect
            id="admissions-worker"
            value={workerId}
            onChange={onWorker}
            placeholder="Todas"
            emptyLabel="Todas"
            loading={socialWorkers.isPending}
            options={(socialWorkers.data ?? []).map((w) => ({ value: w.id, label: w.name }))}
          />
        </Field>
      </div>

      {report && (
        <section aria-labelledby="admissions-conditions" className="border-b border-slate-100 p-4">
          <h2 id="admissions-conditions" className="mb-3 text-sm font-bold text-slate-900">
            {spansTwoMonths(report) ? 'Condición del período' : 'Condición del mes'}
          </h2>
          <div className="grid grid-cols-2 gap-2">
            <GenderConditions label="Mujeres" total={report.total.women} counts={report.total.womenConditions} tone="women" />
            <GenderConditions label="Hombres" total={report.total.men} counts={report.total.menConditions} tone="men" />
          </div>
          <p className="mt-2.5 text-xs text-slate-500">P pobreza · PE pobreza extrema · NA no aplica</p>
        </section>
      )}

      {incomplete.length > 0 && (
        <section
          aria-labelledby="admissions-pending"
          className="border-b border-amber-200 bg-amber-50 p-4 text-[13px] text-amber-900 dark:border-amber-500/30 dark:bg-amber-500/10 dark:text-amber-200"
        >
          <h2 id="admissions-pending" className="font-bold">
            Por completar ({incomplete.length})
          </h2>
          <p className="mt-0.5 text-xs">Solo cuentan en Admisión hasta que se completen.</p>
          <ul className="mt-2 space-y-1.5">
            {incomplete.slice(0, 5).map((item) => (
              <li key={item.id}>
                <span className="font-semibold tabular-nums">HC {item.medicalRecordNumber}</span> · {item.patientName} ·{' '}
                {formatDate(item.admissionDate)} · falta {item.missing.join(', ')}
                {canUpdate && item.canEdit && (
                  <>
                    {' · '}
                    <Link to={`/informes/${item.id}/editar`} className="font-bold underline underline-offset-2">
                      Completar
                    </Link>
                  </>
                )}
              </li>
            ))}
          </ul>
          {incomplete.length > 5 && <p className="mt-1.5 text-xs">y {incomplete.length - 5} más.</p>}
        </section>
      )}

      <div className="grid gap-2 p-4">
        <Button
          icon={<FileDown className="size-4" />}
          loading={downloading === 'pdf'}
          disabled={Boolean(rangeError) || downloading !== null}
          onClick={() => onDownload('pdf')}
        >
          Descargar PDF
        </Button>
        <Button
          variant="secondary"
          icon={<FileSpreadsheet className="size-4" />}
          loading={downloading === 'xlsx'}
          disabled={Boolean(rangeError) || downloading !== null}
          onClick={() => onDownload('xlsx')}
        >
          Descargar Excel
        </Button>
      </div>
    </Card>
  )
}

/** Tarjeta de un género: su total y cuántos con pobreza, pobreza extrema y no aplica. */
function GenderConditions({
  label,
  total,
  counts,
  tone,
}: {
  label: string
  total: number
  counts: AdmissionGroupCounts
  tone: 'women' | 'men'
}) {
  const rows: [string, number, boolean][] = [
    ['P', counts.poverty, false],
    ['PE', counts.extremePoverty, true],
    ['NA', counts.notApplicable, false],
  ]
  return (
    <div
      className={cn(
        'rounded-xl border-t-[3px] bg-slate-50 px-3 py-2.5 dark:bg-slate-800/60',
        tone === 'women' ? 'border-brand-600' : 'border-slate-400',
      )}
    >
      <p className="text-xs font-bold text-slate-500">{label}</p>
      <p className="text-2xl leading-tight font-extrabold text-slate-900 tabular-nums">{total}</p>
      <dl className="mt-1.5 grid grid-cols-[1fr_auto] gap-x-2 gap-y-0.5 text-[13px] tabular-nums">
        {rows.map(([code, value, highlight]) => (
          <div key={code} className="contents">
            <dt className={cn('font-bold', highlight ? 'text-orange-700 dark:text-orange-300' : 'text-slate-500')}>{code}</dt>
            <dd className={cn('text-right font-extrabold', highlight ? 'text-orange-700 dark:text-orange-300' : 'text-slate-900')}>
              {value}
            </dd>
          </div>
        ))}
      </dl>
    </div>
  )
}
