import { useState } from 'react'
import { useNavigate } from 'react-router'
import { Eye, FileDown, FileText, Pencil, Search, X } from 'lucide-react'
import { Button } from '@/components/ui/Button'
import { Card, EmptyState } from '@/components/ui/Feedback'
import { Field } from '@/components/ui/Field'
import { Input } from '@/components/ui/Input'
import { Pagination } from '@/components/ui/Pagination'
import { cn } from '@/lib/cn'
import { useDebouncedValue } from '@/lib/useDebouncedValue'
import { useReportList } from './reportsApi'
import { useReportDownload } from './useReportDownload'

const formatDate = (iso: string) => {
  const [y, m, d] = iso.slice(0, 10).split('-')
  return `${d}/${m}/${y}`
}

/** La API manda las fechas de creación en UTC (a veces sin la "Z"): se leen como UTC. */
const parseUtc = (value: string) => new Date(/[zZ]$|[+-]\d\d:\d\d$/.test(value) ? value : `${value}Z`)

/** "29/11/2026" en la hora del equipo. */
const formatCreated = (value: string) =>
  parseUtc(value).toLocaleDateString('es-VE', { day: '2-digit', month: '2-digit', year: 'numeric' })

/** Inicio del día aaaa-mm-dd (más `days` días) en la hora del equipo, como instante ISO para la API. */
const dayStart = (value: string, days = 0) => {
  const [y, m, d] = value.split('-').map(Number) as [number, number, number]
  return new Date(y, m - 1, d + days).toISOString()
}

interface MyReportsListProps {
  canUpdate: boolean
  /** Administrador: ve los informes de todas las trabajadoras (y la columna de quién firma). */
  showAll: boolean
}

/**
 * Informes registrados: búsqueda al escribir, rangos de fecha de ingreso y de creación (vacío =
 * todos), paginación y, por fila, ver el informe en el sistema, descargar el PDF o editarlo.
 */
export function MyReportsList({ canUpdate, showAll }: MyReportsListProps) {
  const navigate = useNavigate()
  const [search, setSearch] = useState('')
  const [admissionFrom, setAdmissionFrom] = useState('')
  const [admissionTo, setAdmissionTo] = useState('')
  const [createdFrom, setCreatedFrom] = useState('')
  const [createdTo, setCreatedTo] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(10)
  const debouncedSearch = useDebouncedValue(search.trim(), 350)
  const invalidAdmission = Boolean(admissionFrom && admissionTo && admissionTo < admissionFrom)
  const invalidCreated = Boolean(createdFrom && createdTo && createdTo < createdFrom)
  const list = useReportList({
    search: debouncedSearch,
    page,
    pageSize,
    admissionFrom,
    // Rango al revés: no se filtra por la fecha final hasta corregirla.
    admissionTo: invalidAdmission ? '' : admissionTo,
    createdFrom: createdFrom ? dayStart(createdFrom) : '',
    // Hasta el final del día elegido: el inicio del día siguiente (no incluido).
    createdTo: createdTo && !invalidCreated ? dayStart(createdTo, 1) : '',
  })
  const pdf = useReportDownload()

  const items = list.data?.items ?? []
  const empty = !list.isPending && items.length === 0
  const anyFilter = Boolean(search || admissionFrom || admissionTo || createdFrom || createdTo)
  const filtered = Boolean(debouncedSearch || admissionFrom || admissionTo || createdFrom || createdTo)

  const onFilter = (apply: () => void) => {
    apply()
    setPage(1)
  }
  const clearFilters = () =>
    onFilter(() => {
      setSearch('')
      setAdmissionFrom('')
      setAdmissionTo('')
      setCreatedFrom('')
      setCreatedTo('')
    })

  const headers = ['Historia', 'Paciente', 'Cédula', 'Ingreso', 'Creado', ...(showAll ? ['Trabajadora social'] : [])]

  return (
    <Card>
      <div className="grid gap-3 border-b border-slate-200 p-4 sm:grid-cols-2 lg:grid-cols-4 xl:grid-cols-[minmax(0,1fr)_9.5rem_9.5rem_9.5rem_9.5rem_auto] xl:items-start">
        <Field id="reports-search" label="Buscar" className="sm:col-span-2 lg:col-span-4 xl:col-span-1">
          <div className="relative">
            <Search className="pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2 text-slate-400" aria-hidden />
            <Input
              id="reports-search"
              type="search"
              value={search}
              onChange={(e) => onFilter(() => setSearch(e.target.value))}
              placeholder="Historia, nombre o cédula…"
              className="pl-9"
            />
          </div>
        </Field>
        <Field id="reports-from" label="Ingreso desde">
          <Input
            id="reports-from"
            type="date"
            value={admissionFrom}
            max={admissionTo || undefined}
            onChange={(e) => onFilter(() => setAdmissionFrom(e.target.value))}
          />
        </Field>
        <Field id="reports-to" label="Ingreso hasta" error={invalidAdmission ? 'Debe ser igual o posterior a la fecha inicial.' : undefined}>
          <Input
            id="reports-to"
            type="date"
            value={admissionTo}
            min={admissionFrom || undefined}
            invalid={invalidAdmission}
            aria-describedby={invalidAdmission ? 'reports-to-error' : undefined}
            onChange={(e) => onFilter(() => setAdmissionTo(e.target.value))}
          />
        </Field>
        <Field id="reports-created-from" label="Creado desde">
          <Input
            id="reports-created-from"
            type="date"
            value={createdFrom}
            max={createdTo || undefined}
            onChange={(e) => onFilter(() => setCreatedFrom(e.target.value))}
          />
        </Field>
        <Field
          id="reports-created-to"
          label="Creado hasta"
          error={invalidCreated ? 'Debe ser igual o posterior a la fecha inicial.' : undefined}
        >
          <Input
            id="reports-created-to"
            type="date"
            value={createdTo}
            min={createdFrom || undefined}
            invalid={invalidCreated}
            aria-describedby={invalidCreated ? 'reports-created-to-error' : undefined}
            onChange={(e) => onFilter(() => setCreatedTo(e.target.value))}
          />
        </Field>
        {/* Alineado con las cajas (debajo de la altura de las etiquetas), aunque una muestre un error debajo. */}
        <Button
          variant="ghost"
          className="justify-self-start sm:col-span-2 lg:col-span-4 xl:col-span-1 xl:mt-6.5"
          icon={<X className="size-4" />}
          onClick={clearFilters}
          disabled={!anyFilter}
        >
          Limpiar
        </Button>
      </div>

      {empty ? (
        <EmptyState
          icon={FileText}
          title={filtered ? 'Sin resultados' : 'Aún no hay informes'}
          description={
            filtered ? 'Ningún informe coincide con la búsqueda o las fechas.' : 'Los informes que guarde aparecerán aquí.'
          }
        />
      ) : (
        <div className="overflow-x-auto">
          <table className={cn('min-w-full divide-y divide-slate-200 text-sm', list.isPlaceholderData && 'opacity-60')}>
            <thead className="bg-slate-50">
              <tr>
                {headers.map((header, index) => (
                  <th
                    key={header}
                    scope="col"
                    className={cn(
                      'px-4 py-3 text-left text-xs font-semibold tracking-wide text-slate-500 uppercase',
                      index >= 2 && 'hidden md:table-cell',
                    )}
                  >
                    {header}
                  </th>
                ))}
                <th scope="col" className="px-4 py-3">
                  <span className="sr-only">Acciones</span>
                </th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100 bg-surface">
              {list.isPending
                ? Array.from({ length: 4 }, (_, row) => (
                    <tr key={row}>
                      <td colSpan={headers.length + 1} className="px-4 py-3.5">
                        <div className="h-4 w-full max-w-md animate-pulse rounded bg-slate-100" />
                      </td>
                    </tr>
                  ))
                : items.map((report) => (
                    <tr key={report.id} className="hover:bg-hover/70">
                      <td className="px-4 py-3 font-medium whitespace-nowrap text-slate-900 tabular-nums">{report.medicalRecordNumber}</td>
                      <td className="px-4 py-3 text-slate-700">
                        <p className="font-medium text-slate-900">{report.patientName}</p>
                        <p className="mt-0.5 text-xs text-slate-500 md:hidden">
                          {[report.identityCard, `Ingreso ${formatDate(report.admissionDate)}`].filter(Boolean).join(' · ')}
                        </p>
                      </td>
                      <td className="hidden px-4 py-3 whitespace-nowrap text-slate-700 tabular-nums md:table-cell">
                        {report.identityCard ?? '—'}
                      </td>
                      <td className="hidden px-4 py-3 whitespace-nowrap text-slate-700 tabular-nums md:table-cell">
                        {formatDate(report.admissionDate)}
                      </td>
                      <td className="hidden px-4 py-3 whitespace-nowrap text-slate-700 tabular-nums md:table-cell">
                        {formatCreated(report.createdAt)}
                      </td>
                      {showAll && (
                        <td className="hidden px-4 py-3 text-slate-700 md:table-cell">
                          {report.socialWorkerName ?? <span className="text-slate-400">Sin asignar</span>}
                        </td>
                      )}
                      <td className="px-4 py-2 text-right whitespace-nowrap">
                        <div className="inline-flex gap-1">
                          <Button
                            variant="ghost"
                            size="icon"
                            title="Ver informe"
                            aria-label={`Ver informe: ${report.patientName}`}
                            onClick={() => navigate(`/informes/${report.id}`)}
                          >
                            <Eye className="size-4" />
                          </Button>
                          <Button
                            variant="ghost"
                            size="icon"
                            title="Descargar PDF"
                            aria-label={`Descargar PDF: ${report.patientName}`}
                            loading={pdf.downloadingId === report.id}
                            onClick={() => void pdf.download(report)}
                          >
                            {pdf.downloadingId !== report.id && <FileDown className="size-4" />}
                          </Button>
                          {canUpdate && (
                            <Button
                              variant="ghost"
                              size="icon"
                              title="Editar"
                              aria-label={`Editar: ${report.patientName}`}
                              onClick={() => navigate(`/informes/${report.id}/editar`)}
                            >
                              <Pencil className="size-4" />
                            </Button>
                          )}
                        </div>
                      </td>
                    </tr>
                  ))}
            </tbody>
          </table>
        </div>
      )}

      {list.data && list.data.totalCount > 0 && (
        <Pagination
          page={list.data.page}
          pageSize={list.data.pageSize}
          totalCount={list.data.totalCount}
          totalPages={list.data.totalPages}
          onPageChange={setPage}
          onPageSizeChange={(size) => {
            setPageSize(size)
            setPage(1)
          }}
        />
      )}
      {pdf.dialog}
    </Card>
  )
}
