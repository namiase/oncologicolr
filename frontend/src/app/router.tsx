import type { ReactNode } from 'react'
import { createBrowserRouter, Navigate } from 'react-router'
import { AppLayout } from '@/components/layout/AppLayout'
import { ProtectedRoute, PublicOnlyRoute, RequireMenu } from '@/components/layout/AuthGuards'
import { NotFoundPage } from '@/components/layout/NotFoundPage'
import { LoginPage } from '@/features/auth/LoginPage'
import { MenuCodes, type MenuCode } from '@/types/api'
import {
  CompanySettingsPage,
  CreateReportPage,
  DailyCasesPage,
  DashboardPage,
  EditReportPage,
  MasterTablesPage,
  ReportsListPage,
  ReportsPage,
  ReportViewPage,
  SocialWorkersPage,
  UsersPage,
} from './lazyPages'

/** Ruta protegida por permiso de menú (RoleMenu.CanView). */
const guarded = (path: string, code: MenuCode, page: ReactNode) => ({
  path,
  element: <RequireMenu code={code}>{page}</RequireMenu>,
})

export const router = createBrowserRouter([
  {
    path: '/login',
    element: (
      <PublicOnlyRoute>
        <LoginPage />
      </PublicOnlyRoute>
    ),
  },
  {
    element: (
      <ProtectedRoute>
        <AppLayout />
      </ProtectedRoute>
    ),
    children: [
      { index: true, element: <Navigate to="/inicio" replace /> },
      guarded('inicio', MenuCodes.Home, <DashboardPage />),
      // Entrevista preliminar: Consultar (lista) y Crear (formulario por pasos).
      guarded('informes', MenuCodes.ConsultReports, <ReportsListPage />),
      guarded('informes/nuevo', MenuCodes.CreateReport, <CreateReportPage />),
      // Ver el informe en el sistema (con descargar, editar e historial); se llega al guardar.
      guarded('informes/:id', MenuCodes.ConsultReports, <ReportViewPage />),
      guarded('informes/:id/editar', MenuCodes.CreateReport, <EditReportPage />),
      { path: 'configuracion', element: <Navigate to="/configuracion/tablas-maestras" replace /> },
      guarded('configuracion/tablas-maestras/:catalogKey?', MenuCodes.MasterTables, <MasterTablesPage />),
      guarded('configuracion/trabajadoras-sociales', MenuCodes.SocialWorkers, <SocialWorkersPage />),
      guarded('configuracion/usuarios', MenuCodes.Users, <UsersPage />),
      guarded('configuracion/empresa', MenuCodes.CompanySettings, <CompanySettingsPage />),
      // Reportes: relación por vulnerabilidad (mensual) y relación diaria de casos atendidos.
      guarded('reportes', MenuCodes.Reports, <ReportsPage />),
      guarded('reportes/relacion-diaria', MenuCodes.DailyCases, <DailyCasesPage />),
      { path: '*', element: <NotFoundPage /> },
    ],
  },
])
