import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router'
import { ArrowRight, FilePlus } from 'lucide-react'
import { buttonClass } from '@/components/ui/buttonStyles'
import { Card, Spinner } from '@/components/ui/Feedback'
import { usePermissions } from '@/features/auth/usePermissions'
import { useReportList } from '@/features/reports-create/reportsApi'
import { api } from '@/lib/api'
import { cn } from '@/lib/cn'
import { formatLongDate, formatMonth, formatNumber, todayISO } from '@/lib/format'
import { useAuthStore } from '@/stores/authStore'
import { MenuCodes } from '@/types/api'

interface DashboardWorkerCount {
  /** null: entrevistas sin trabajadora asignada. */
  socialWorkerId: string | null
  name: string
  interviews: number
}

interface DashboardDay {
  /** aaaa-mm-dd */
  date: string
  interviews: number
}

interface DashboardMonth {
  year: number
  /** 1 = enero. */
  month: number
  interviews: number
}

/** Entrevistas preliminares de todas las trabajadoras, por fecha de ingreso. */
interface DashboardSummary {
  /** aaaa-mm-dd */
  date: string
  interviewsToday: number
  /** Todas las trabajadoras activas (también con 0), de más a menos. */
  todayBySocialWorker: DashboardWorkerCount[]
  interviewsThisMonth: number
  /** Cada día del mes hasta hoy. */
  monthDays: DashboardDay[]
  /** Los últimos 3 meses, del más antiguo al actual. */
  lastMonths: DashboardMonth[]
}

const SHORT_MONTHS = ['Ene', 'Feb', 'Mar', 'Abr', 'May', 'Jun', 'Jul', 'Ago', 'Sep', 'Oct', 'Nov', 'Dic']

const dayName = new Intl.DateTimeFormat('es-VE', { weekday: 'long', day: 'numeric' })
const time = new Intl.DateTimeFormat('es-VE', { timeStyle: 'short' })
const dayAndTime = new Intl.DateTimeFormat('es-VE', { day: '2-digit', month: '2-digit', hour: 'numeric', minute: '2-digit' })

/** "Lunes 23" a partir de "2026-11-23" (sin pasar por UTC). */
const describeDay = (iso: string) => {
  const [y, m, d] = iso.split('-').map(Number) as [number, number, number]
  const text = dayName.format(new Date(y, m - 1, d))
  return text.charAt(0).toUpperCase() + text.slice(1)
}

const greeting = (hour: number) => (hour < 12 ? 'Buenos días' : hour < 19 ? 'Buenas tardes' : 'Buenas noches')

/** Lo primero que se ve: las entrevistas de hoy, por trabajadora, y la acción principal. */
function TodayCard({ summary }: { summary?: DashboardSummary }) {
  const canCreate = usePermissions(MenuCodes.CreateReport).canCreate
  const canDailyCases = usePermissions(MenuCodes.DailyCases).canView
  const canVulnerability = usePermissions(MenuCodes.Reports).canView

  return (
    <Card className="flex flex-col gap-5 p-5 sm:p-6 md:flex-row md:items-center">
      <div className="min-w-0">
        <p className="text-sm font-semibold text-slate-500">Entrevistas de hoy</p>
        <p className="mt-1.5 text-6xl leading-none font-extrabold tracking-tight text-slate-900">
          {summary ? formatNumber(summary.interviewsToday) : '—'}
        </p>
        {summary && summary.todayBySocialWorker.length > 0 && (
          <p className="mt-3 flex flex-wrap gap-x-3 gap-y-1 text-sm text-slate-500">
            {summary.todayBySocialWorker.map((worker) => (
              <span key={worker.socialWorkerId ?? 'none'}>
                {worker.name} <b className="font-bold text-slate-700">{formatNumber(worker.interviews)}</b>
              </span>
            ))}
          </p>
        )}
      </div>
      {(canCreate || canDailyCases || canVulnerability) && (
        <div className="flex flex-col gap-2 md:ml-auto md:w-72 md:shrink-0">
          {canCreate && (
            <Link to="/informes/nuevo" className={buttonClass('primary', 'lg', 'w-full')}>
              <FilePlus className="size-5" aria-hidden />
              Nueva entrevista
            </Link>
          )}
          {(canDailyCases || canVulnerability) && (
            <div className="flex gap-2">
              {canDailyCases && (
                <Link to="/reportes/relacion-diaria" className={buttonClass('secondary', 'md', 'flex-1 px-3')}>
                  Relación diaria
                </Link>
              )}
              {canVulnerability && (
                <Link to="/reportes" className={buttonClass('secondary', 'md', 'flex-1 px-3')}>
                  Vulnerabilidad
                </Link>
              )}
            </div>
          )}
        </div>
      )}
    </Card>
  )
}

/** Una barra por día del mes hasta hoy (los días sin entrevistas quedan vacíos); hoy, en el color de marca. */
function MonthCard({ summary }: { summary?: DashboardSummary }) {
  const current = summary?.lastMonths.at(-1)
  const days = summary?.monthDays ?? []
  const max = Math.max(0, ...days.map((d) => d.interviews))
  const count = days.length
  // Marcas del eje: los días 1, 8, 15, 22 y 29 que no queden pegadas a "Hoy".
  const ticks = [1, 8, 15, 22, 29].filter((day) => day === 1 || day <= count - 3)

  return (
    <Card className="relative p-5">
      <h2 className="text-sm font-semibold text-slate-500">
        {current ? `${formatMonth(current.year, current.month)}, hasta hoy` : 'Este mes'}
      </h2>
      <p className="mt-1 text-3xl font-extrabold tracking-tight text-slate-900">
        {summary ? formatNumber(summary.interviewsThisMonth) : '—'}
        <span className="ml-1.5 text-sm font-semibold tracking-normal text-slate-500">entrevistas</span>
      </p>
      <div className="mt-4 flex h-24 items-end gap-[3px] border-b border-slate-200" aria-hidden>
        {days.map((day, index) => (
          <div key={day.date} className="flex h-full flex-1 items-end" title={`${describeDay(day.date)}: ${day.interviews}`}>
            {day.interviews > 0 && (
              <div
                className={cn(
                  'w-full rounded-t-[3px]',
                  index === count - 1 ? 'bg-brand-600 dark:bg-brand-400' : 'bg-brand-600/30 dark:bg-brand-400/30',
                )}
                style={{ height: `${(day.interviews / max) * 100}%` }}
              />
            )}
          </div>
        ))}
      </div>
      {count > 0 && (
        <div className="relative mt-1.5 h-4 text-xs text-slate-500 tabular-nums" aria-hidden>
          {ticks.map((day) => (
            <span
              key={day}
              className="absolute -translate-x-1/2"
              style={{ left: `${((day - 0.5) / count) * 100}%` }}
            >
              {day === 1 && current ? `1 ${SHORT_MONTHS[current.month - 1]!.toLowerCase()}` : day}
            </span>
          ))}
          <span className="absolute right-0">Hoy</span>
        </div>
      )}
      {/* Para lectores de pantalla: la misma información que las barras. */}
      <table className="sr-only">
        <caption>Entrevistas por día</caption>
        <tbody>
          {days.map((day) => (
            <tr key={day.date}>
              <th scope="row">{describeDay(day.date)}</th>
              <td>{day.interviews}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </Card>
  )
}

/** Tres columnas: el mes en curso en el color de marca y los dos anteriores en gris (son el contexto). */
function LastMonthsCard({ months }: { months: DashboardMonth[] }) {
  const max = Math.max(0, ...months.map((m) => m.interviews))
  return (
    <Card className="p-5">
      <h2 className="text-sm font-semibold text-slate-500">Últimos 3 meses</h2>
      <ul className="mt-3 flex h-32 items-end justify-around border-b border-slate-200">
        {months.map((m, index) => {
          const isCurrent = index === months.length - 1
          return (
            <li
              key={`${m.year}-${m.month}`}
              className="flex w-24 flex-col items-center gap-1.5"
              aria-label={`${formatMonth(m.year, m.month)}${isCurrent ? ' (en curso)' : ''}: ${m.interviews} entrevistas`}
            >
              <span className="text-sm font-extrabold text-slate-900 tabular-nums" aria-hidden>
                {formatNumber(m.interviews)}
              </span>
              {m.interviews > 0 && (
                <div
                  aria-hidden
                  className={cn('w-6 rounded-t-[4px]', isCurrent ? 'bg-brand-600 dark:bg-brand-400' : 'bg-slate-400')}
                  style={{ height: Math.max(4, Math.round((m.interviews / max) * 88)) }}
                />
              )}
            </li>
          )
        })}
      </ul>
      <div className="mt-1.5 flex justify-around text-xs text-slate-500" aria-hidden>
        {months.map((m, index) => (
          <span key={`${m.year}-${m.month}`} className={cn('w-24 text-center whitespace-nowrap', index === months.length - 1 && 'font-bold text-slate-900')}>
            {SHORT_MONTHS[m.month - 1]}
            {index === months.length - 1 && ' · en curso'}
          </span>
        ))}
      </div>
    </Card>
  )
}

/** Las últimas entrevistas guardadas que el usuario puede ver (las mismas de Consultar). */
function RecentInterviews() {
  const recent = useReportList({ search: '', page: 1, pageSize: 7 })
  const today = todayISO()
  const when = (iso: string) => {
    const date = new Date(iso)
    const local = `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`
    return local === today ? time.format(date) : dayAndTime.format(date)
  }
  const items = recent.data?.items ?? []

  return (
    <Card className="overflow-hidden">
      <div className="flex items-baseline justify-between gap-3 px-4 pt-4 pb-2.5">
        <h2 className="text-[15px] font-bold text-slate-900">Últimas entrevistas</h2>
        <span className="text-xs text-slate-500">Las más recientes</span>
      </div>
      {recent.isPending ? (
        <div className="px-4 pb-4">
          <Spinner />
        </div>
      ) : recent.isError ? (
        <p className="px-4 pb-4 text-sm text-slate-500">No se pudo cargar la lista. Recargue la página.</p>
      ) : items.length === 0 ? (
        <p className="px-4 pb-4 text-sm text-slate-500">Todavía no hay entrevistas guardadas.</p>
      ) : (
        <ul>
          {items.map((report) => (
            <li key={report.id} className="flex items-center gap-3 border-t border-slate-100 px-4 py-2">
              <div className="min-w-0 flex-1">
                <p className="truncate text-sm font-bold text-slate-900">{report.patientName}</p>
                <p className="truncate text-xs text-slate-500">
                  HC {report.medicalRecordNumber} · {report.socialWorkerName ?? 'Sin trabajadora'} · {when(report.createdAt)}
                </p>
              </div>
              <Link
                to={`/informes/${report.id}`}
                className="-mr-2 flex min-h-11 items-center px-2 text-sm font-bold text-brand-700 hover:text-brand-800 lg:min-h-9 dark:text-brand-300"
                aria-label={`Ver informe: ${report.patientName}`}
              >
                Ver
              </Link>
            </li>
          ))}
        </ul>
      )}
      <Link
        to="/informes"
        className="flex min-h-11 items-center gap-1.5 border-t border-slate-100 px-4 text-sm font-bold text-brand-700 hover:text-brand-800 dark:text-brand-300"
      >
        Ver todas en Consultar
        <ArrowRight className="size-4" aria-hidden />
      </Link>
    </Card>
  )
}

export function DashboardPage() {
  const user = useAuthStore((s) => s.user)
  // "Hoy" y "este mes" son los del equipo del usuario, no los del servidor.
  const [today] = useState(todayISO)
  const summary = useQuery({
    queryKey: ['dashboard', 'summary', today],
    queryFn: async () => (await api.get<DashboardSummary>('/dashboard/summary', { params: { date: today } })).data,
  })
  const canConsult = usePermissions(MenuCodes.ConsultReports).canView

  const [now] = useState(() => new Date())
  const firstName = user?.fullName.split(' ')[0] ?? ''

  return (
    <div className={cn('grid items-start gap-5', canConsult && 'xl:grid-cols-[minmax(0,1fr)_21rem]')}>
      <div className="min-w-0 space-y-4">
        <div className="mb-5">
          <p className="text-sm font-medium text-slate-500 first-letter:uppercase">{formatLongDate(now)}</p>
          <h1 className="mt-1 text-2xl font-bold tracking-tight text-slate-900">
            {greeting(now.getHours())}, {firstName}
          </h1>
        </div>
        {summary.isError && (
          <p className="text-sm text-slate-500">No se pudieron cargar las entrevistas del inicio. Recargue la página.</p>
        )}
        <TodayCard summary={summary.data} />
        <div className="grid gap-4 md:grid-cols-[3fr_2fr]">
          <MonthCard summary={summary.data} />
          {summary.data ? (
            <LastMonthsCard months={summary.data.lastMonths} />
          ) : (
            <Card className="flex min-h-48 items-center justify-center p-5">{!summary.isError && <Spinner />}</Card>
          )}
        </div>
      </div>
      {canConsult && (
        <div className="xl:pt-2">
          <RecentInterviews />
        </div>
      )}
    </div>
  )
}
