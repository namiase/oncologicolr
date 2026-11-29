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
import { ADULT_AGES, OLDER_AGES } from './AdmissionsTable'
import { downloadDailyCases, useDailyCases, type DailyCase, type DailyCasesFormat, type DailyCasesReport } from './dailyCasesApi'

const pad = (n: number) => String(n).padStart(2, '0')
const iso = (date: Date) => `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`

/** La fecha aaaa-mm-dd corrida `days` días. */
const addDays = (value: string, days: number) => {
  const [y, m, d] = value.split('-').map(Number) as [number, number, number]
  return iso(new Date(y, m - 1, d + days))
}

const DAYS = ['Domingo', 'Lunes', 'Martes', 'Miércoles', 'Jueves', 'Viernes', 'Sábado']
const MONTHS = ['enero', 'febrero', 'marzo', 'abril', 'mayo', 'junio', 'julio', 'agosto', 'septiembre', 'octubre', 'noviembre', 'diciembre']

/** "Lunes 16 de noviembre de 2026" (igual que DailyCasesBuilder.DateLabel en el backend). */
const longDate = (value: string) => {
  const [y, m, d] = value.split('-').map(Number) as [number, number, number]
  return `${DAYS[new Date(y, m - 1, d).getDay()]} ${d} de ${MONTHS[m - 1]} de ${y}`
}

/**
 * Relación diaria Admisión (la hoja "Relación diaria de casos atendidos en servicio de admisión"),
 * armada con las entrevistas preliminares del día: a la izquierda la tabla con las columnas de la
 * hoja; a la derecha el día, la trabajadora, el resumen y las descargas (PDF vertical o Excel).
 */
export function DailyCasesPage() {
  const [today] = useState(() => iso(new Date()))
  const [date, setDate] = useState(today)
  // Cualquier usuario consulta el suyo o el de cualquier trabajadora social. Por defecto, el de la
  // trabajadora vinculada al usuario; '' = todas.
  const context = useReportContext()
  const [chosenWorker, setChosenWorker] = useState<string | null>(null)
  const workerId = chosenWorker ?? context.data?.socialWorker?.id ?? ''
  const [downloading, setDownloading] = useState<DailyCasesFormat | null>(null)

  const params = { date, socialWorkerId: workerId || undefined }
  // Se espera a saber la trabajadora del usuario, para no pedir primero la de todas.
  const report = useDailyCases(params, Boolean(date) && !context.isPending)
  const data = report.data

  const download = async (format: DailyCasesFormat) => {
    setDownloading(format)
    try {
      await downloadDailyCases(params, format)
    } catch (error) {
      toast.error(`No se pudo descargar la relación. ${getErrorMessage(error, '')}`.trim())
    } finally {
      setDownloading(null)
    }
  }

  return (
    <>
      <PageHeader title="Relación diaria Admisión" description="Casos atendidos en servicio de admisión, por fecha de ingreso." />
      <div className="grid items-start gap-5 xl:grid-cols-[minmax(0,1fr)_19rem]">
        <div className={cn('min-w-0', report.isPlaceholderData && 'opacity-60')}>
          {!date ? (
            <Card className="p-4 text-sm text-slate-500">Elija la fecha para ver la relación.</Card>
          ) : report.isPending ? (
            <Card>
              <Spinner className="p-10" />
            </Card>
          ) : report.isError ? (
            <Card className="p-4 text-sm text-red-600 dark:text-red-400">{getErrorMessage(report.error)}</Card>
          ) : data ? (
            <CasesTable report={data} />
          ) : null}
        </div>

        <DayPanel
          date={date}
          today={today}
          workerId={workerId}
          report={data}
          downloading={downloading}
          onDate={setDate}
          onWorker={setChosenWorker}
          onDownload={(format) => void download(format)}
        />
      </div>
    </>
  )
}

// ---------------------------------------------------------------------------------------------
// Tabla con las columnas de la hoja
// ---------------------------------------------------------------------------------------------

const th = 'border-l border-slate-200 px-2 py-2 text-center font-semibold first:border-l-0'

function CasesTable({ report }: { report: DailyCasesReport }) {
  const { canUpdate } = usePermissions(MenuCodes.CreateReport)

  if (report.cases.length === 0) {
    return (
      <Card className="p-6 text-sm text-slate-600">
        <p className="font-semibold text-slate-900">No hay casos con fecha de ingreso el {report.dateLabel.toLowerCase()}.</p>
        <p className="mt-1">La relación se arma con las entrevistas preliminares que tienen esa fecha de ingreso.</p>
      </Card>
    )
  }

  return (
    <Card className="overflow-hidden">
      {/* relative: los textos solo para lectores de pantalla (sr-only) quedan dentro del desplazamiento
          y no ensanchan la página en el celular. */}
      <div className="relative overflow-x-auto">
        <table className="min-w-full border-collapse text-sm">
          <caption className="sr-only">Casos atendidos el {report.dateLabel}</caption>
          <thead className="bg-slate-50 text-xs text-slate-600">
            <tr className="border-b border-slate-200">
              <th scope="col" rowSpan={2} className={cn(th, 'text-left')}>
                Historia clínica
              </th>
              <th scope="col" rowSpan={2} className={cn(th, 'text-left')}>
                Apellido y nombre
              </th>
              <th scope="col" rowSpan={2} className={th}>
                Edad
              </th>
              <th scope="col" rowSpan={2} className={cn(th, 'text-left')}>
                Localidad
              </th>
              <th scope="colgroup" colSpan={2} className={th} title={`${ADULT_AGES} años`}>
                Adulto
              </th>
              <th scope="colgroup" colSpan={2} className={th} title={`${OLDER_AGES} años`}>
                Adulto mayor
              </th>
              <th scope="col" rowSpan={2} className={th}>
                Graffar estrato
              </th>
            </tr>
            <tr className="border-b border-slate-200">
              {['Adulto: femenino', 'Adulto: masculino', 'Adulto mayor: femenino', 'Adulto mayor: masculino'].map((title, index) => (
                <th key={title} scope="col" className={cn(th, 'w-9 border-l')} title={title}>
                  <abbr title={title} className="no-underline">
                    {index % 2 === 0 ? 'F' : 'M'}
                  </abbr>
                </th>
              ))}
            </tr>
          </thead>
          <tbody className="divide-y divide-slate-100 bg-surface">
            {report.cases.map((item) => (
              <CaseRow key={item.id} item={item} canEdit={canUpdate && item.canEdit} />
            ))}
          </tbody>
        </table>
      </div>
      <p className="border-t border-slate-100 px-4 py-2.5 text-xs text-slate-500">
        {report.cases.length} {report.cases.length === 1 ? 'caso atendido' : 'casos atendidos'} · Edad en años cumplidos · Adulto:{' '}
        {ADULT_AGES} años · Adulto mayor: {OLDER_AGES} · Graffar estrato: tipo de condición de la entrevista · En el PDF y
        el Excel la columna Observación sale vacía, para escribir a mano.
      </p>
    </Card>
  )
}

const td = 'border-l border-slate-100 px-2 py-2 align-top first:border-l-0'
const missing = <span className="text-slate-300">—</span>

function CaseRow({ item, canEdit }: { item: DailyCase; canEdit: boolean }) {
  const mark = (group: DailyCase['ageGroup'], sex: DailyCase['sex']) => (
    <td className={cn(td, 'text-center font-bold text-slate-900')}>
      {item.ageGroup === group && item.sex === sex ? (
        <>
          <span aria-hidden>X</span>
          <span className="sr-only">Sí</span>
        </>
      ) : null}
    </td>
  )

  return (
    <tr className="hover:bg-hover/70">
      <td className={cn(td, 'font-medium whitespace-nowrap tabular-nums')}>
        {canEdit ? (
          <Link to={`/informes/${item.id}/editar`} className="text-brand-700 underline-offset-2 hover:underline dark:text-brand-300">
            {item.medicalRecordNumber}
          </Link>
        ) : (
          item.medicalRecordNumber
        )}
      </td>
      <td className={cn(td, 'min-w-44 font-medium text-slate-900')}>{item.patientName}</td>
      <td className={cn(td, 'text-center whitespace-nowrap')}>{item.age ?? missing}</td>
      <td className={cn(td, 'min-w-32')}>{item.locality ?? missing}</td>
      {mark('adult', 'F')}
      {mark('adult', 'M')}
      {mark('older', 'F')}
      {mark('older', 'M')}
      <td className={cn(td, 'min-w-24 text-center font-semibold')}>{item.conditionName ?? missing}</td>
    </tr>
  )
}

// ---------------------------------------------------------------------------------------------
// Panel derecho: día, trabajadora, resumen y descargas
// ---------------------------------------------------------------------------------------------

interface DayPanelProps {
  date: string
  today: string
  workerId: string
  report: DailyCasesReport | undefined
  downloading: DailyCasesFormat | null
  onDate: (date: string) => void
  onWorker: (id: string) => void
  onDownload: (format: DailyCasesFormat) => void
}

function DayPanel({ date, today, workerId, report, downloading, onDate, onWorker, onDownload }: DayPanelProps) {
  const socialWorkers = useLookup('/social-workers/lookup')
  const cases = report?.cases ?? []
  const count = (predicate: (item: DailyCase) => boolean) => cases.filter(predicate).length

  return (
    <Card className="order-first overflow-hidden xl:sticky xl:top-20 xl:order-0">
      <div className="space-y-3 border-b border-slate-100 p-4">
        <div className="flex items-center justify-between gap-2">
          <Button variant="secondary" size="icon" aria-label="Día anterior" disabled={!date} onClick={() => onDate(addDays(date, -1))}>
            <ChevronLeft className="size-4" />
          </Button>
          <p className="text-center text-sm font-extrabold text-slate-900" aria-live="polite">
            {date ? longDate(date) : 'Elija la fecha'}
          </p>
          <Button variant="secondary" size="icon" aria-label="Día siguiente" disabled={!date} onClick={() => onDate(addDays(date, 1))}>
            <ChevronRight className="size-4" />
          </Button>
        </div>
        <Field id="daily-date" label="Fecha de ingreso">
          <Input id="daily-date" type="date" value={date} required onChange={(e) => onDate(e.target.value)} />
        </Field>
        {date !== today && (
          <button
            type="button"
            className="text-xs font-semibold text-brand-700 underline-offset-2 hover:underline dark:text-brand-300"
            onClick={() => onDate(today)}
          >
            Ir a hoy
          </button>
        )}
        <Field id="daily-worker" label="Trabajadora social">
          <SearchableSelect
            id="daily-worker"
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
        <section aria-labelledby="daily-summary" className="border-b border-slate-100 p-4">
          <h2 id="daily-summary" className="text-sm font-bold text-slate-900">
            Casos del día
          </h2>
          <p className="mt-1 text-3xl font-extrabold text-slate-900 tabular-nums">{cases.length}</p>
          <dl className="mt-2 grid grid-cols-2 gap-x-3 gap-y-1 text-[13px]">
            <Stat label="Mujeres" value={count((c) => c.sex === 'F')} />
            <Stat label="Hombres" value={count((c) => c.sex === 'M')} />
            <Stat label="Adultos" value={count((c) => c.ageGroup === 'adult')} />
            <Stat label="Adultos mayores" value={count((c) => c.ageGroup === 'older')} />
            <Stat label="Pobreza" value={count((c) => c.conditionType === 'P')} />
            <Stat label="Pobreza extrema" value={count((c) => c.conditionType === 'PE')} highlight />
          </dl>
        </section>
      )}

      <div className="grid gap-2 p-4">
        <Button
          icon={<FileDown className="size-4" />}
          loading={downloading === 'pdf'}
          disabled={!date || downloading !== null}
          onClick={() => onDownload('pdf')}
        >
          Descargar PDF
        </Button>
        <Button
          variant="secondary"
          icon={<FileSpreadsheet className="size-4" />}
          loading={downloading === 'xlsx'}
          disabled={!date || downloading !== null}
          onClick={() => onDownload('xlsx')}
        >
          Descargar Excel
        </Button>
        <p className="text-xs text-slate-500">El PDF sale en hoja Carta vertical, con filas en blanco para anotar a mano.</p>
      </div>
    </Card>
  )
}

function Stat({ label, value, highlight }: { label: string; value: number; highlight?: boolean }) {
  return (
    <div className="flex items-baseline justify-between gap-2">
      <dt className="text-slate-500">{label}</dt>
      <dd className={cn('font-bold tabular-nums', highlight && value > 0 ? 'text-orange-700 dark:text-orange-400' : 'text-slate-900')}>
        {value}
      </dd>
    </div>
  )
}
