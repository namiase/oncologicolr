import { cn } from '@/lib/cn'

/** "1.500" */
const formatCount = (n: number) => n.toLocaleString('es-VE')

interface CharCounterProps {
  length: number
  max: number
  /** id del texto "Máximo N caracteres." para el aria-describedby del campo. */
  id: string
}

/**
 * "12 / 150" debajo del campo, a la derecha: cuánto se escribió y el máximo que admite (en ámbar
 * desde el 90 %). Los lectores de pantalla leen, en su lugar, "Máximo 150 caracteres." (`id`).
 */
export function CharCounter({ length, max, id }: CharCounterProps) {
  const near = length >= max * 0.9
  return (
    <>
      <span
        aria-hidden
        className={cn(
          'mt-1 block text-right text-xs tabular-nums',
          near ? 'font-semibold text-amber-700 dark:text-amber-400' : 'text-slate-500',
        )}
      >
        {formatCount(length)} / {formatCount(max)}
      </span>
      <span id={id} className="sr-only">
        Máximo {formatCount(max)} caracteres.
      </span>
    </>
  )
}
