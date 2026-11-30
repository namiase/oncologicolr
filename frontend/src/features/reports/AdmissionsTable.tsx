import type { ReactNode } from 'react'
import { cn } from '@/lib/cn'
import type { AdmissionCounts, AdmissionReportWeek } from './admissionsApi'

/** Edades de los grupos (copia de AdmissionReportBuilder en el backend). */
export const ADULT_AGES = '18 a 54'
export const OLDER_AGES = '55 o más'

interface Column {
  header: string
  /** Nombre completo para lectores de pantalla y la ayuda al pasar el mouse. */
  title: string
  value: (c: AdmissionCounts) => number
  /** Total de género o de admisión: se destaca. */
  total?: boolean
}

const conditions = (group: string, pick: (c: AdmissionCounts) => AdmissionCounts['adultWomen']): Column[] => [
  { header: 'P', title: `${group}: pobreza`, value: (c) => pick(c).poverty },
  { header: 'PE', title: `${group}: pobreza extrema`, value: (c) => pick(c).extremePoverty },
  { header: 'NA', title: `${group}: no aplica`, value: (c) => pick(c).notApplicable },
]

/** Columnas en el orden de la hoja en papel. */
const COLUMNS: Column[] = [
  { header: 'Mujer F', title: 'Total de mujeres', value: (c) => c.women, total: true },
  { header: 'MA', title: `Mujer adulta (${ADULT_AGES} años)`, value: (c) => c.adultWomen.total },
  ...conditions('Mujer adulta', (c) => c.adultWomen),
  { header: 'MAM', title: `Mujer adulta mayor (${OLDER_AGES} años)`, value: (c) => c.olderWomen.total },
  ...conditions('Mujer adulta mayor', (c) => c.olderWomen),
  { header: 'Hombre M', title: 'Total de hombres', value: (c) => c.men, total: true },
  { header: 'HA', title: `Hombre adulto (${ADULT_AGES} años)`, value: (c) => c.adultMen.total },
  ...conditions('Hombre adulto', (c) => c.adultMen),
  { header: 'HAM', title: `Hombre adulto mayor (${OLDER_AGES} años)`, value: (c) => c.olderMen.total },
  ...conditions('Hombre adulto mayor', (c) => c.olderMen),
  { header: 'Admisión', title: 'Total de admisiones', value: (c) => c.admissions, total: true },
]

/**
 * Primera fila del encabezado, como en la hoja: "Género" sobre Mujer F y Hombre M, "Condición" sobre
 * P, PE y NA, "Total" sobre Admisión. MA, MAM, HA y HAM ocupan las dos filas (column: su columna).
 */
const GROUPS: { title: string; span: number; column?: number }[] = [
  { title: 'Género', span: 1 },
  { title: 'MA', span: 1, column: 1 },
  { title: 'Condición', span: 3 },
  { title: 'MAM', span: 1, column: 5 },
  { title: 'Condición', span: 3 },
  { title: 'Género', span: 1 },
  { title: 'HA', span: 1, column: 10 },
  { title: 'Condición', span: 3 },
  { title: 'HAM', span: 1, column: 14 },
  { title: 'Condición', span: 3 },
  { title: 'Total', span: 1 },
]

/** Columnas cuyo encabezado ya ocupa las dos filas. */
const BOTH_ROWS = new Set(GROUPS.flatMap((group) => (group.column === undefined ? [] : [group.column])))

type RowKind = 'day' | 'week' | 'grand'

function CountsRow({ label, counts, kind, title }: { label: string; counts: AdmissionCounts; kind: RowKind; title?: string }) {
  return (
    <tr
      className={cn(
        kind === 'week' && 'bg-slate-50 font-semibold',
        kind === 'grand' && 'bg-slate-100 font-bold',
        kind === 'day' && 'hover:bg-hover/70',
      )}
    >
      <th
        scope="row"
        title={title}
        className={cn(
          'sticky left-0 z-1 border-r border-slate-200 px-3 py-2 text-left text-xs whitespace-nowrap',
          kind === 'day' ? 'bg-surface font-medium text-slate-700' : 'text-slate-900',
          kind === 'week' && 'bg-slate-50',
          kind === 'grand' && 'bg-slate-100',
        )}
      >
        {label}
      </th>
      {COLUMNS.map((column, index) => {
        const value = column.value(counts)
        return (
          <td
            key={index}
            className={cn(
              'px-1.5 py-2 text-center tabular-nums',
              column.total && 'font-bold text-slate-900',
              !column.total && (value === 0 && kind === 'day' ? 'text-slate-300' : 'text-slate-700'),
              (index === 0 || index === 9 || index === 18) && 'border-l border-slate-200',
            )}
          >
            {value}
          </td>
        )
      })}
    </tr>
  )
}

/**
 * Anchos fijos de las columnas: todas las tablas (cada semana y el total general) quedan alineadas
 * una debajo de la otra, aunque cada una esté en su propia tarjeta.
 */
const LABEL_WIDTH = '8.5rem'
const columnWidth = (index: number) => (COLUMNS[index]!.total ? '4.75rem' : BOTH_ROWS.has(index) ? '3rem' : '2.5rem')

/** Tabla con el encabezado de la hoja en papel; las filas las pone quien la usa. */
function AdmissionsTable({ month, caption, children }: { month: string; caption: string; children: ReactNode }) {
  return (
    <div className="overflow-x-auto">
      <table className="w-full min-w-[65rem] table-fixed border-collapse text-sm">
        <caption className="sr-only">{caption}</caption>
        <colgroup>
          <col style={{ width: LABEL_WIDTH }} />
          {COLUMNS.map((_, index) => (
            <col key={index} style={{ width: columnWidth(index) }} />
          ))}
        </colgroup>
        <thead className="bg-slate-50 text-xs text-slate-600">
          <tr className="border-b border-slate-200">
            {/* Como la hoja: el mes sobre "Fecha" (en un reporte de dos meses ocupa dos líneas). */}
            <th
              scope="col"
              className="sticky left-0 z-1 border-r border-slate-200 bg-slate-50 px-3 py-2 text-left leading-tight font-semibold"
            >
              {month}
            </th>
            {GROUPS.map((group, index) => {
              const column = group.column === undefined ? undefined : COLUMNS[group.column]
              return column ? (
                <th
                  key={index}
                  scope="col"
                  rowSpan={2}
                  title={column.title}
                  className="border-l border-slate-200 px-1.5 py-2 text-center align-middle font-semibold whitespace-nowrap"
                >
                  <abbr title={column.title} className="no-underline">
                    {group.title}
                  </abbr>
                </th>
              ) : (
                <th
                  key={index}
                  scope="colgroup"
                  colSpan={group.span}
                  className="border-l border-slate-200 px-2 py-2 text-center font-semibold whitespace-nowrap"
                >
                  {group.title}
                </th>
              )
            })}
          </tr>
          <tr className="border-b border-slate-200">
            <th
              scope="col"
              className="sticky left-0 z-1 border-r border-slate-200 bg-slate-50 px-3 py-2 text-left font-semibold"
            >
              Fecha
            </th>
            {COLUMNS.map((column, index) =>
              BOTH_ROWS.has(index) ? null : (
                <th
                  key={index}
                  scope="col"
                  title={column.title}
                  className={cn(
                    'px-1.5 py-2 text-center font-semibold whitespace-nowrap',
                    (index === 0 || index === 9 || index === 18) && 'border-l border-slate-200',
                    column.total && 'text-slate-800',
                  )}
                >
                  <abbr title={column.title} className="no-underline">
                    {column.header}
                  </abbr>
                </th>
              ),
            )}
          </tr>
        </thead>
        <tbody className="divide-y divide-slate-100 bg-surface">{children}</tbody>
      </table>
    </div>
  )
}

/**
 * Una semana de la hoja de admisiones: una fila por día (lunes a jueves, y otros días si hubo
 * ingresos) y el total de la semana.
 */
export function WeekTable({ month, week, caption }: { month: string; week: AdmissionReportWeek; caption: string }) {
  return (
    <AdmissionsTable month={month} caption={caption}>
      {week.days.map((day) => (
        <CountsRow key={day.date} label={day.label} counts={day.counts} kind="day" title={day.date} />
      ))}
      <CountsRow label="TOTAL" counts={week.total} kind="week" title="Total de la semana" />
    </AdmissionsTable>
  )
}

/** El total general del período con todas las columnas, igual que la última fila del PDF y del Excel. */
export function GrandTotalTable({ month, total }: { month: string; total: AdmissionCounts }) {
  return (
    <AdmissionsTable month={month} caption="Total general del período">
      <CountsRow label="TOTAL GENERAL" counts={total} kind="grand" title="Total general del período" />
    </AdmissionsTable>
  )
}
