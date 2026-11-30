import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router'
import { ArrowRight, CalendarCheck, CalendarDays, ChartPie, Database, FilePlus, ListChecks, Users, type LucideIcon } from 'lucide-react'
import { Card, Spinner } from '@/components/ui/Feedback'
import { usePermissions } from '@/features/auth/usePermissions'
import { api } from '@/lib/api'
import { cn } from '@/lib/cn'
import { formatLongDate, formatMonth, formatNumber, todayISO } from '@/lib/format'
import { useAuthStore } from '@/stores/authStore'
import { MenuCodes } from '@/types/api'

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
  interviewsThisMonth: number
  /** Los últimos 3 meses, del más antiguo al actual. */
  lastMonths: DashboardMonth[]
}

const greeting = (hour: number) => (hour < 12 ? 'Buenos días' : hour < 19 ? 'Buenas tardes' : 'Buenas noches')

interface StatCardProps {
  label: string
  value: string
  icon: LucideIcon
  hint?: string
}

function StatCard({ label, value, icon: Icon, hint }: StatCardProps) {
  return (
    <Card className="p-5">
      <div className="flex items-start justify-between gap-3">
        <div>
          <p className="text-sm font-semibold text-slate-500">{label}</p>
          <p className="mt-2 text-3xl font-extrabold tracking-tight text-slate-900">{value}</p>
          {hint && <p className="mt-1.5 text-xs font-medium text-slate-500">{hint}</p>}
        </div>
        <span className="flex size-9 shrink-0 items-center justify-center rounded-[10px] bg-brand-50 text-brand-700 dark:bg-brand-500/15 dark:text-brand-300">
          <Icon className="size-[18px]" aria-hidden />
        </span>
      </div>
    </Card>
  )
}

/**
 * Un mes por fila: nombre, barra y cifra. El mes en curso va en el color de marca y los
 * anteriores en gris (son el contexto). Cada cifra está escrita: la barra solo la acompaña.
 */
function MonthComparison({ months, className }: { months: DashboardMonth[]; className?: string }) {
  const max = Math.max(0, ...months.map((m) => m.interviews))
  const current = months.at(-1)
  const previous = months.at(-2)

  return (
    <Card className={cn('flex flex-col p-5', className)}>
      <h3 className="text-sm font-semibold text-slate-500">Comparación de los últimos 3 meses</h3>
      <table className="mt-3 w-full border-separate border-spacing-y-3 text-sm" aria-label="Entrevistas preliminares por mes">
        <tbody>
          {months.map((m) => {
            const isCurrent = m === current
            const width = max > 0 ? (m.interviews / max) * 100 : 0
            return (
              <tr key={`${m.year}-${m.month}`}>
                <th scope="row" className="w-36 pr-4 text-left align-middle font-semibold text-slate-700">
                  {formatMonth(m.year, m.month)}
                  {isCurrent && <span className="block text-xs font-medium text-slate-500">En curso</span>}
                </th>
                <td className="align-middle">
                  {m.interviews > 0 && (
                    <div
                      className={cn(
                        'h-3 min-w-1 rounded-r-[4px]',
                        isCurrent ? 'bg-brand-600 dark:bg-brand-400' : 'bg-slate-400',
                      )}
                      style={{ width: `${width}%` }}
                    />
                  )}
                </td>
                <td className="w-16 pl-4 text-right align-middle text-base font-bold text-slate-900 tabular-nums">
                  {formatNumber(m.interviews)}
                </td>
              </tr>
            )
          })}
        </tbody>
      </table>
      {current && previous && (
        <p className="mt-auto border-t border-slate-100 pt-3 text-sm text-slate-500">
          {monthComparisonText(current, previous)}
        </p>
      )}
    </Card>
  )
}

/** "Noviembre 2026 lleva 412 entrevistas: 43 menos que octubre 2026." (el mes en curso aún no termina). */
function monthComparisonText(current: DashboardMonth, previous: DashboardMonth) {
  const name = formatMonth(current.year, current.month)
  const before = formatMonth(previous.year, previous.month).toLowerCase()
  const count = `${formatNumber(current.interviews)} ${current.interviews === 1 ? 'entrevista' : 'entrevistas'}`
  const diff = current.interviews - previous.interviews
  if (diff === 0) return `${name} lleva ${count}: las mismas que ${before}.`
  return `${name} lleva ${count}: ${formatNumber(Math.abs(diff))} ${diff > 0 ? 'más' : 'menos'} que ${before}.`
}

interface QuickLinkProps {
  to: string
  title: string
  description: string
  icon: LucideIcon
}

function QuickLink({ to, title, description, icon: Icon }: QuickLinkProps) {
  return (
    <Link
      to={to}
      className="group flex items-start gap-3 rounded-[14px] bg-surface p-4 ring-1 ring-slate-200 transition hover:ring-brand-300 dark:hover:ring-brand-700"
    >
      <Icon className="mt-0.5 size-5 shrink-0 text-brand-700 dark:text-brand-400" aria-hidden />
      <span className="min-w-0 flex-1">
        <span className="block font-bold text-slate-900">{title}</span>
        <span className="mt-0.5 block text-sm text-slate-500">{description}</span>
      </span>
      <ArrowRight
        className="mt-0.5 size-4 shrink-0 text-slate-500 transition-transform group-hover:translate-x-0.5 group-hover:text-brand-700 dark:group-hover:text-brand-400"
        aria-hidden
      />
    </Link>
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
  const canCreateReport = usePermissions(MenuCodes.CreateReport).canCreate
  const canVulnerability = usePermissions(MenuCodes.Reports).canView
  const canDailyCases = usePermissions(MenuCodes.DailyCases).canView
  const canMasterTables = usePermissions(MenuCodes.MasterTables).canView
  const canSocialWorkers = usePermissions(MenuCodes.SocialWorkers).canView

  const [now] = useState(() => new Date())
  const firstName = user?.fullName.split(' ')[0] ?? ''
  const value = (n: number | undefined) => (n === undefined ? '—' : formatNumber(n))
  const currentMonth = summary.data?.lastMonths.at(-1)

  return (
    <div className="space-y-8">
      <div>
        <p className="text-sm font-medium text-slate-500 first-letter:uppercase">{formatLongDate(now)}</p>
        <h1 className="mt-1 text-2xl font-bold tracking-tight text-slate-900">
          {greeting(now.getHours())}, {firstName}
        </h1>
      </div>

      <section aria-labelledby="interviews-title">
        <div className="flex flex-wrap items-baseline justify-between gap-x-4 gap-y-1">
          <h2 id="interviews-title" className="text-base font-bold text-slate-900">
            Entrevistas preliminares
          </h2>
          <p className="text-sm text-slate-500">De todas las trabajadoras sociales, por fecha de ingreso.</p>
        </div>
        <div className="mt-3 grid gap-4 lg:grid-cols-3">
          <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-1">
            <StatCard label="Realizadas hoy" value={value(summary.data?.interviewsToday)} icon={CalendarCheck} />
            <StatCard
              label="Realizadas en el mes"
              value={value(summary.data?.interviewsThisMonth)}
              icon={CalendarDays}
              hint={currentMonth ? `${formatMonth(currentMonth.year, currentMonth.month)}, hasta hoy` : undefined}
            />
          </div>
          {summary.data ? (
            <MonthComparison months={summary.data.lastMonths} className="lg:col-span-2" />
          ) : (
            <Card className="flex min-h-48 items-center justify-center p-5 lg:col-span-2">
              {summary.isError ? (
                <p className="text-sm text-slate-500">No se pudo cargar la comparación. Recargue la página.</p>
              ) : (
                <Spinner />
              )}
            </Card>
          )}
        </div>
      </section>

      <section aria-labelledby="quick-actions">
        <h2 id="quick-actions" className="text-base font-bold text-slate-900">
          Accesos rápidos
        </h2>
        <div className="mt-3 grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
          {canCreateReport && (
            <QuickLink to="/informes/nuevo" title="Nueva entrevista" description="Inicie una entrevista preliminar." icon={FilePlus} />
          )}
          {canVulnerability && (
            <QuickLink
              to="/reportes"
              title="Relación por vulnerabilidad"
              description="Admisiones del mes por género, edad y tipo de condición."
              icon={ChartPie}
            />
          )}
          {canDailyCases && (
            <QuickLink
              to="/reportes/relacion-diaria"
              title="Relación diaria Admisión"
              description="Casos atendidos en admisión en un día, en PDF o Excel."
              icon={ListChecks}
            />
          )}
          {canSocialWorkers && (
            <QuickLink
              to="/configuracion/trabajadoras-sociales"
              title="Trabajadoras sociales"
              description="Registre y actualice el personal."
              icon={Users}
            />
          )}
          {canMasterTables && (
            <QuickLink
              to="/configuracion/tablas-maestras"
              title="Tablas maestras"
              description="Catálogos de sexo, parentesco, ubicación y más."
              icon={Database}
            />
          )}
        </div>
      </section>
    </div>
  )
}
