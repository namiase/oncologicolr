import { useState, type ComponentProps } from 'react'
import { Eye, EyeOff } from 'lucide-react'
import { cn } from '@/lib/cn'
import { Input } from './Input'

type PasswordInputProps = Omit<ComponentProps<typeof Input>, 'type' | 'keepCase' | 'trailing'>

/**
 * Contraseña con el ojo para verla mientras se escribe y volver a ocultarla. Siempre se ve como
 * se escribe (nunca en mayúsculas) y sin corrector, que podría enviarla a revisar fuera del equipo.
 */
export function PasswordInput({ className, disabled, ...props }: PasswordInputProps) {
  const [visible, setVisible] = useState(false)
  const label = visible ? 'Ocultar contraseña' : 'Mostrar contraseña'

  return (
    <Input
      {...props}
      disabled={disabled}
      type={visible ? 'text' : 'password'}
      keepCase
      spellCheck={false}
      autoCapitalize="none"
      autoCorrect="off"
      className={cn('pr-11', className)}
      trailing={
        <button
          type="button"
          onClick={() => setVisible(!visible)}
          disabled={disabled}
          aria-label={label}
          title={label}
          className="absolute inset-y-0 right-0 flex w-11 items-center justify-center rounded-r-[10px] text-slate-500 hover:text-slate-700 disabled:cursor-not-allowed disabled:opacity-50"
        >
          {visible ? <EyeOff className="size-4" aria-hidden /> : <Eye className="size-4" aria-hidden />}
        </button>
      }
    />
  )
}
