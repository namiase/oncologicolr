import { useEffect, useMemo, useState } from 'react'
import { useNavigate, useParams } from 'react-router'
import { useQuery } from '@tanstack/react-query'
import { isAxiosError } from 'axios'
import { ArrowLeft, FileDown, FilePlus, FileX, History, Pencil } from 'lucide-react'
import { useLookup } from '@/components/crud/useCrudResource'
import { Button } from '@/components/ui/Button'
import { Card, EmptyState, PageHeader, Spinner } from '@/components/ui/Feedback'
import { Field } from '@/components/ui/Field'
import { SearchableSelect } from '@/components/ui/SearchableSelect'
import { usePermissions } from '@/features/auth/usePermissions'
import { api } from '@/lib/api'
import { downloadBlob, fileNameFromDisposition } from '@/lib/download'
import { getErrorMessage } from '@/lib/errors'
import { MenuCodes } from '@/types/api'
import { ReportHistoryDialog } from './ReportHistoryDialog'
import { reportsApi, useReportContext } from './reportsApi'

const LIST_PATH = '/informes'

const formatDate = (iso: string) => {
  const [y, m, d] = iso.slice(0, 10).split('-')
  return `${d}/${m}/${y}`
}

/** El PDF de la entrevista, tal como se imprime (2 hojas Carta), con el nombre que propone la API. */
async function fetchPdf(id: string, signerId: string | undefined, signal: AbortSignal) {
  const response = await api.get<Blob>(`/social-reports/${id}/pdf`, {
    responseType: 'blob',
    params: signerId ? { socialWorkerId: signerId } : undefined,
    signal,
  })
  const fileName = fileNameFromDisposition(response.headers['content-disposition'] as string | undefined, 'Entrevista.pdf')
  // Con el tipo PDF explícito el navegador lo muestra en la página en lugar de descargarlo.
  return { blob: new Blob([response.data], { type: 'application/pdf' }), fileName }
}

/**
 * Ver un informe: el PDF se muestra dentro del sistema (no hace falta descargarlo para verlo), con
 * los botones para descargarlo, editarlo, ver su historial o crear otra entrevista. Aquí llega la
 * usuaria después de guardar (al crear o al editar). Un administrador elige quién firma: el PDF se
 * vuelve a armar con esa firma (solo para el PDF; no cambia el informe).
 */
export function ReportViewPage() {
  const { id = '' } = useParams()
  const navigate = useNavigate()
  const permissions = usePermissions(MenuCodes.CreateReport)
  const context = useReportContext()
  const isAdministrator = context.data?.canChooseSocialWorker ?? false
  const socialWorkers = useLookup(isAdministrator ? '/social-workers/lookup' : undefined)
  const [showHistory, setShowHistory] = useState(false)
  // Firma elegida por el administrador; null = la trabajadora del informe.
  const [chosenSigner, setChosenSigner] = useState<string | null>(null)

  const report = useQuery({
    queryKey: ['social-reports', 'detail', id],
    queryFn: () => reportsApi.get(id),
    enabled: Boolean(id),
    retry: (count, error) => !(isAxiosError(error) && error.response?.status === 404) && count < 2,
  })
  const signer = isAdministrator ? (chosenSigner ?? report.data?.socialWorkerId ?? '') : undefined

  const pdf = useQuery({
    queryKey: ['social-reports', 'pdf', id, signer ?? null],
    queryFn: ({ signal }) => fetchPdf(id, signer || undefined, signal),
    enabled: report.isSuccess && !context.isPending,
    // Siempre el PDF del informe tal como está guardado: no se guarda en caché al salir.
    gcTime: 0,
  })

  // El PDF se muestra desde una dirección temporal del navegador; se libera al cambiarlo o al salir.
  const url = useMemo(() => (pdf.data ? URL.createObjectURL(pdf.data.blob) : null), [pdf.data])
  useEffect(() => () => (url ? URL.revokeObjectURL(url) : undefined), [url])

  const back = (
    <Button variant="secondary" icon={<ArrowLeft className="size-4" />} onClick={() => navigate(LIST_PATH)}>
      Volver a los informes
    </Button>
  )

  if (report.isPending) return <Spinner className="p-8" />

  if (report.isError) {
    const notFound = isAxiosError(report.error) && report.error.response?.status === 404
    return (
      <Card>
        <EmptyState
          icon={FileX}
          title={notFound ? 'Informe no encontrado' : 'No se pudo cargar el informe'}
          description={notFound ? 'El informe no existe o no tiene acceso a él.' : getErrorMessage(report.error)}
          action={back}
        />
      </Card>
    )
  }

  const current = report.data
  const patient = `${current.lastNames}, ${current.firstNames}`

  return (
    <>
      <PageHeader
        title="Entrevista preliminar"
        description={`${patient} · Historia clínica ${current.medicalRecordNumber} · Ingreso ${formatDate(current.admissionDate)}`}
        actions={back}
      />

      <Card className="mb-4 flex flex-wrap items-end gap-2 p-3 sm:p-4">
        {isAdministrator && (
          <Field
            id="view-signer"
            label="Firma del PDF"
            hint="Solo para el PDF: no cambia el informe."
            className="mr-auto w-full sm:w-72"
          >
            <SearchableSelect
              id="view-signer"
              value={signer ?? ''}
              options={(socialWorkers.data ?? []).map((w) => ({ value: w.id, label: w.name, keywords: w.code ?? undefined }))}
              loading={socialWorkers.isPending}
              placeholder="Firma en blanco"
              emptyLabel="Firma en blanco"
              describedBy="view-signer-hint"
              onChange={setChosenSigner}
            />
          </Field>
        )}
        <div className={isAdministrator ? 'flex flex-wrap gap-2' : 'flex w-full flex-wrap gap-2'}>
          <Button
            icon={<FileDown className="size-4" />}
            disabled={!pdf.data}
            onClick={() => pdf.data && downloadBlob(pdf.data.blob, pdf.data.fileName)}
          >
            Descargar PDF
          </Button>
          {permissions.canUpdate && (
            <Button variant="secondary" icon={<Pencil className="size-4" />} onClick={() => navigate(`/informes/${id}/editar`)}>
              Editar
            </Button>
          )}
          <Button variant="secondary" icon={<History className="size-4" />} onClick={() => setShowHistory(true)}>
            Historial
          </Button>
          {permissions.canCreate && (
            <Button variant="ghost" icon={<FilePlus className="size-4" />} onClick={() => navigate('/informes/nuevo')}>
              Nueva entrevista
            </Button>
          )}
        </div>
      </Card>

      <Card className="overflow-hidden">
        {pdf.isError ? (
          <p className="p-6 text-sm text-red-600 dark:text-red-400">No se pudo mostrar el informe. {getErrorMessage(pdf.error, '')}</p>
        ) : url ? (
          <iframe
            title={`Entrevista preliminar de ${patient}`}
            src={`${url}#view=FitH`}
            className="block h-[calc(100dvh-16rem)] min-h-128 w-full bg-slate-100"
          />
        ) : (
          <Spinner className="p-16" label="Preparando el informe…" />
        )}
      </Card>
      <p className="mt-2 text-xs text-slate-500">
        Si el informe no se ve (algunos celulares no muestran PDF dentro de la página), use Descargar PDF.
      </p>

      {showHistory && <ReportHistoryDialog reportId={id} onClose={() => setShowHistory(false)} />}
    </>
  )
}
