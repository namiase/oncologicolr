import { cn } from '@/lib/cn'

export type ButtonVariant = 'primary' | 'secondary' | 'ghost' | 'danger'
export type ButtonSize = 'sm' | 'md' | 'lg' | 'icon'

const variants: Record<ButtonVariant, string> = {
  // brand-700 (no brand-600): el texto blanco necesita 4,5:1 de contraste.
  primary: 'bg-brand-700 font-bold text-white shadow-sm hover:bg-brand-800 disabled:bg-brand-700/60',
  secondary: 'bg-surface text-slate-700 shadow-sm ring-1 ring-inset ring-control hover:bg-hover',
  ghost: 'text-slate-600 hover:bg-slate-100 hover:text-slate-900',
  danger: 'bg-red-600 font-bold text-white shadow-sm hover:bg-red-700 disabled:bg-red-600/60',
}

const sizes: Record<ButtonSize, string> = {
  sm: 'h-11 gap-1.5 rounded-lg px-3 text-sm lg:h-8',
  md: 'h-11 gap-2 rounded-[10px] px-4 text-sm lg:h-10',
  lg: 'h-12 gap-2 rounded-xl px-5 text-[15px]',
  // 44 px en pantallas táctiles (guía de objetivos táctiles); 36 px en escritorio.
  icon: 'size-11 rounded-[10px] lg:size-9',
}

/** Clases del botón. También sirven para que un enlace (Link) a otra pantalla se vea como botón. */
export const buttonClass = (variant: ButtonVariant = 'primary', size: ButtonSize = 'md', className?: string) =>
  cn(
    'inline-flex shrink-0 items-center justify-center font-semibold transition-colors disabled:cursor-not-allowed disabled:opacity-70',
    variants[variant],
    sizes[size],
    className,
  )
