import { useNavigate } from 'react-router'
import { useQueryClient } from '@tanstack/react-query'
import { toast } from 'sonner'
import { Spinner } from '@/components/ui/Feedback'
import { getErrorMessage } from '@/lib/errors'
import { ReportForm } from './ReportForm'
import { useReportContext, type SocialReport } from './reportsApi'

/**
 * Entrevista preliminar → Crear. Solo el título y el formulario: la barra de pasos ya dice dónde
 * se está, y la lista de informes está en "Consultar". Al guardar se abre el informe en el sistema,
 * con los botones para descargarlo o editarlo.
 */
export function CreateReportPage() {
  const context = useReportContext()
  const queryClient = useQueryClient()
  const navigate = useNavigate()

  const onSaved = async (report: SocialReport) => {
    void queryClient.invalidateQueries({ queryKey: ['social-reports', 'list'] })
    void queryClient.invalidateQueries({ queryKey: ['dashboard'] })
    queryClient.setQueryData(['social-reports', 'detail', report.id], report)
    toast.success('Informe guardado.')
    navigate(`/informes/${report.id}`)
  }

  return (
    <>
      <h1 className="mb-4 text-xl font-bold tracking-tight text-slate-900">Nueva entrevista preliminar</h1>

      {context.isPending ? (
        <Spinner className="p-8" />
      ) : context.isError ? (
        <p className="text-sm text-red-600 dark:text-red-400">{getErrorMessage(context.error)}</p>
      ) : (
        <ReportForm mode="create" context={context.data} onSaved={onSaved} />
      )}
    </>
  )
}
