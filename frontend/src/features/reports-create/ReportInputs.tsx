import type { ReactNode } from 'react'
import { Card } from '@/components/ui/Feedback'

/** Sección numerada del formulario, en el mismo orden que el formulario en papel. */
export function Section({
  number,
  title,
  description,
  children,
}: {
  number: number
  title: string
  description?: string
  children: ReactNode
}) {
  const headingId = `seccion-${number}`
  return (
    <Card className="p-5 sm:p-6">
      <section aria-labelledby={headingId}>
        <div className="mb-5 flex items-start gap-3">
          <span
            className="flex size-7 shrink-0 items-center justify-center rounded-full bg-brand-50 text-xs font-bold text-brand-700 dark:bg-brand-500/15 dark:text-brand-300"
            aria-hidden
          >
            {number}
          </span>
          <div>
            <h2 id={headingId} className="text-base font-bold text-slate-900">
              {title}
            </h2>
            {description && <p className="mt-0.5 text-sm text-slate-500">{description}</p>}
          </div>
        </div>
        <div className="grid gap-x-4 gap-y-5 sm:grid-cols-2 lg:grid-cols-6">{children}</div>
      </section>
    </Card>
  )
}
