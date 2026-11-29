import { FilePlus, Pencil } from 'lucide-react'
import { Button } from '@/components/ui/Button'
import { Spinner } from '@/components/ui/Feedback'
import { Modal } from '@/components/ui/Modal'
import { getErrorMessage } from '@/lib/errors'
import { useReportHistory } from './reportsApi'

const dateTime = new Intl.DateTimeFormat('es-VE', { dateStyle: 'short', timeStyle: 'short' })

/** Cada vez que se guardó el informe: fecha y hora, quién y qué campos cambió. */
export function ReportHistoryDialog({ reportId, onClose }: { reportId: string; onClose: () => void }) {
  const history = useReportHistory(reportId, true)

  return (
    <Modal
      open
      onClose={onClose}
      title="Historial de cambios"
      description="Cada vez que se guardó el informe: cuándo, quién y qué cambió."
      footer={
        <Button variant="secondary" onClick={onClose}>
          Cerrar
        </Button>
      }
    >
      {history.isPending ? (
        <Spinner />
      ) : history.isError ? (
        <p className="text-sm text-red-600 dark:text-red-400">{getErrorMessage(history.error)}</p>
      ) : history.data.length === 0 ? (
        <p className="text-sm text-slate-500">Todavía no hay cambios registrados.</p>
      ) : (
        <ol className="space-y-4">
          {history.data.map((change) => {
            const created = change.action === 'created'
            const Icon = created ? FilePlus : Pencil
            return (
              <li key={change.id} className="flex gap-3">
                <span className="mt-0.5 flex size-8 shrink-0 items-center justify-center rounded-full bg-brand-50 text-brand-700 dark:bg-brand-500/15 dark:text-brand-300">
                  <Icon className="size-4" aria-hidden />
                </span>
                <div className="min-w-0 text-sm">
                  <p className="font-semibold text-slate-900">
                    {created ? 'Creó el informe' : 'Guardó cambios'}
                    <span className="font-normal text-slate-600"> · {change.userFullName}</span>
                  </p>
                  <p className="text-xs text-slate-500 tabular-nums">
                    <time dateTime={change.at}>{dateTime.format(new Date(change.at))}</time> · usuario {change.username}
                  </p>
                  {!created && change.changedFields && (
                    <p className="mt-1 text-slate-700">
                      {change.changedFields.length === 0 ? 'Sin cambios en los datos.' : `Cambió: ${change.changedFields.join(', ')}.`}
                    </p>
                  )}
                </div>
              </li>
            )
          })}
        </ol>
      )}
    </Modal>
  )
}
