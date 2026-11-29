import { useNavigate } from 'react-router'
import { Plus } from 'lucide-react'
import { Button } from '@/components/ui/Button'
import { PageHeader } from '@/components/ui/Feedback'
import { usePermissions } from '@/features/auth/usePermissions'
import { MenuCodes } from '@/types/api'
import { MyReportsList } from './MyReportsList'
import { useReportContext } from './reportsApi'

/** Entrevista preliminar → Consultar: informes registrados, con el botón Nuevo para crear uno. */
export function ReportsListPage() {
  const navigate = useNavigate()
  const context = useReportContext()
  const { canCreate, canUpdate } = usePermissions(MenuCodes.CreateReport)

  return (
    <>
      <PageHeader
        title="Informes registrados"
        actions={
          canCreate && (
            <Button icon={<Plus className="size-4" />} onClick={() => navigate('/informes/nuevo')}>
              Nuevo
            </Button>
          )
        }
      />
      <MyReportsList canUpdate={canUpdate} showAll={Boolean(context.data?.canChooseSocialWorker)} />
    </>
  )
}
