import { useId } from 'react'
import type { FieldError, UseFormRegisterReturn } from 'react-hook-form'
import { Field } from './Field'
import { describedBy } from './fieldStyles'
import { PasswordInput } from './PasswordInput'

interface PasswordFieldProps {
  label: string
  registration: UseFormRegisterReturn
  error?: FieldError
  hint?: string
  autoComplete?: string
  autoFocus?: boolean
  /** Muestra el contador "0 / 128" (PASSWORD_MAX_LENGTH). */
  maxLength?: number
}

/** Campo de contraseña con etiqueta, ayuda, error accesibles y el ojo para verla. */
export function PasswordField({ label, registration, error, hint, autoComplete = 'new-password', autoFocus, maxLength }: PasswordFieldProps) {
  const id = useId()
  return (
    <Field id={id} label={label} required error={error?.message} hint={hint}>
      <PasswordInput
        id={id}
        autoComplete={autoComplete}
        autoFocus={autoFocus}
        maxLength={maxLength}
        invalid={Boolean(error)}
        aria-describedby={describedBy(id, error?.message, hint)}
        {...registration}
      />
    </Field>
  )
}
