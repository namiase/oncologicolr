const dateTime = new Intl.DateTimeFormat('es-VE', { dateStyle: 'medium', timeStyle: 'short' })
const longDate = new Intl.DateTimeFormat('es-VE', { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' })
const monthName = new Intl.DateTimeFormat('es-VE', { month: 'long' })

export const formatDateTime = (iso: string | null | undefined) => (iso ? dateTime.format(new Date(iso)) : '—')

export const formatLongDate = (date: Date) => longDate.format(date)

export const formatNumber = (value: number) => value.toLocaleString('es-VE')

/** "Noviembre 2026" (month: 1 = enero). */
export const formatMonth = (year: number, month: number) => {
  const name = monthName.format(new Date(year, month - 1, 1))
  return `${name.charAt(0).toUpperCase()}${name.slice(1)} ${year}`
}

const pad = (n: number) => String(n).padStart(2, '0')

/** Fecha de hoy (aaaa-mm-dd) en la zona horaria del equipo. */
export const todayISO = () => {
  const now = new Date()
  return `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`
}
