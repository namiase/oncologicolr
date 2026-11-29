import { useState, type Ref } from 'react'
import { Input } from './Input'
import { SearchableSelect, type SearchableOption } from './SearchableSelect'

type Prefix = 'V' | 'E'

const NATIONALITIES: SearchableOption[] = [
  { value: 'V', label: 'V (venezolano)', short: 'V' },
  { value: 'E', label: 'E (extranjero)', short: 'E' },
]

interface IdentityCardInputProps {
  id: string
  /** "V-12345678", o '' si no hay número. */
  value: string
  onChange: (value: string) => void
  onBlur?: () => void
  invalid?: boolean
  describedBy?: string
  /** Para llevar el cursor al número cuando hay un error. */
  ref?: Ref<HTMLInputElement>
}

/**
 * Cédula en dos partes: la nacionalidad (V o E) en una lista y el número aparte, solo dígitos.
 * El valor es "V-12345678" (el formato que guarda la API) o '' si no hay número.
 */
export function IdentityCardInput({ id, value, onChange, onBlur, invalid, describedBy, ref }: IdentityCardInputProps) {
  const parsed = /^([VE])-(\d*)$/.exec(value)
  const [localPrefix, setLocalPrefix] = useState<Prefix>('V')
  const prefix = (parsed?.[1] as Prefix | undefined) ?? localPrefix
  const number = parsed?.[2] ?? ''
  const emit = (p: Prefix, n: string) => onChange(n ? `${p}-${n}` : '')

  return (
    <div className="flex gap-2">
      <div className="w-18 shrink-0">
        <SearchableSelect
          id={`${id}-nationality`}
          ariaLabel="Nacionalidad"
          value={prefix}
          options={NATIONALITIES}
          invalid={invalid}
          describedBy={describedBy}
          onBlur={onBlur}
          onChange={(next) => {
            setLocalPrefix(next as Prefix)
            emit(next as Prefix, number)
          }}
        />
      </div>
      <Input
        id={id}
        ref={ref}
        inputMode="numeric"
        autoComplete="off"
        placeholder="12345678"
        maxLength={9}
        value={number}
        invalid={invalid}
        aria-describedby={describedBy}
        onBlur={onBlur}
        onChange={(e) => emit(prefix, e.target.value.replace(/\D/g, ''))}
      />
    </div>
  )
}
