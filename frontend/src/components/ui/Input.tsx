import { useCallback, useId, useImperativeHandle, useLayoutEffect, useRef, useState, type ComponentProps, type ReactNode, type Ref } from 'react'
import { cn } from '@/lib/cn'
import { CharCounter } from './CharCounter'
import { controlClass } from './fieldStyles'

/** Cajas donde se escribe texto: con maxLength muestran debajo el contador "12 / 150". */
const TEXT_TYPES = new Set(['text', 'search', 'email', 'tel', 'url', 'password'])

/**
 * Lo escrito se ve en mayúsculas, que se leen más fácil. Solo cambia cómo se ve: se guarda como se
 * escribió (la API pone la mayúscula inicial en nombres y textos). Usuario, correo y contraseñas
 * se ven tal cual, porque ahí importa cómo se escriben; keepCase deja así cualquier otro campo.
 */
const UPPERCASE_TYPES = new Set(['text', 'search', 'tel'])
const KEEP_CASE_AUTOCOMPLETE = /username|email|password|one-time-code|url/
const UPPERCASE_CLASS = 'uppercase placeholder:normal-case'

const showsUppercase = (type: string | undefined, autoComplete: string | undefined, keepCase: boolean | undefined) =>
  !keepCase && UPPERCASE_TYPES.has(type ?? 'text') && !KEEP_CASE_AUTOCOMPLETE.test(autoComplete ?? '')

const joinIds = (...ids: (string | undefined)[]) => ids.filter(Boolean).join(' ') || undefined

/**
 * Largo del texto del campo para el contador. Con `value` se toma de ahí; sin él (campos de
 * react-hook-form con register) se lee del campo, porque el formulario pone el valor directo en
 * él (al montar o con reset) sin avisar con un evento. Se lee tras cada dibujo y al escribir o
 * salir del campo: un setValue que no vuelva a dibujar el formulario se ve al tocar el campo.
 */
function useTextLength<T extends HTMLInputElement | HTMLTextAreaElement>(enabled: boolean, value: unknown, ref: Ref<T> | undefined) {
  const elementRef = useRef<T>(null)
  // El ref de quien usa el campo (p. ej. el de register) recibe el elemento mismo.
  useImperativeHandle(ref, () => elementRef.current as T)

  const controlled = value !== undefined && value !== null
  const [domLength, setDomLength] = useState(0)
  const read = useCallback(() => {
    if (enabled && !controlled && elementRef.current) setDomLength(elementRef.current.value.length)
  }, [enabled, controlled])

  // Tras cada dibujo: si el valor cambió sin evento, el contador se pone al día.
  useLayoutEffect(read)

  return { elementRef, read, length: controlled ? String(value).length : domLength }
}

interface InputProps extends ComponentProps<'input'> {
  invalid?: boolean
  /** Clases del contenedor del campo y su contador (p. ej. el ancho dentro de una fila). */
  containerClassName?: string
  /** Se ve como se escribe, sin pasar a mayúsculas (p. ej. usuario o correo). */
  keepCase?: boolean
  /**
   * Botón dentro de la caja, a la derecha (p. ej. el ojo de la contraseña). Se posiciona solo
   * contra la caja, no contra el contador de abajo; la caja debe dejarle espacio (pr-11).
   */
  trailing?: ReactNode
}

/**
 * Caja de texto. Con maxLength (y si se puede escribir en ella) muestra debajo cuántos
 * caracteres lleva y el máximo que admite el campo, igual que las áreas de texto.
 */
export function Input({ invalid, className, containerClassName, keepCase, trailing, ref, ...props }: InputProps) {
  const max = props.maxLength ?? 0
  const counted = max > 0 && TEXT_TYPES.has(props.type ?? 'text') && !props.readOnly && !props.disabled
  const { elementRef, read, length } = useTextLength<HTMLInputElement>(counted, props.value, ref)
  const maxId = useId()
  const uppercase = showsUppercase(props.type, props.autoComplete, keepCase)
  const classes = cn(controlClass(invalid), 'h-11 lg:h-10', uppercase && UPPERCASE_CLASS, className)

  const input = counted ? (
    <input
      aria-invalid={invalid || undefined}
      className={classes}
      {...props}
      ref={elementRef}
      aria-describedby={joinIds(props['aria-describedby'], maxId)}
      onChange={(event) => {
        props.onChange?.(event)
        read()
      }}
      onBlur={(event) => {
        props.onBlur?.(event)
        read() // al salir puede cambiar el texto (mayúscula inicial)
      }}
    />
  ) : (
    <input aria-invalid={invalid || undefined} className={classes} {...props} ref={elementRef} />
  )

  const box = trailing ? (
    <div className="relative">
      {input}
      {trailing}
    </div>
  ) : (
    input
  )

  if (!counted) return box

  return (
    <div className={cn('w-full', containerClassName)}>
      {box}
      <CharCounter id={maxId} length={length} max={max} />
    </div>
  )
}

interface TextareaProps extends ComponentProps<'textarea'> {
  invalid?: boolean
  /** Se ve como se escribe, sin pasar a mayúsculas. */
  keepCase?: boolean
}

/** Área de texto, en mayúsculas. Con maxLength muestra debajo cuántos caracteres lleva y el máximo. */
export function Textarea({ invalid, className, keepCase, ref, ...props }: TextareaProps) {
  const max = props.maxLength ?? 0
  const counted = max > 0 && !props.readOnly && !props.disabled
  const { elementRef, read, length } = useTextLength<HTMLTextAreaElement>(counted, props.value, ref)
  const maxId = useId()
  const classes = cn(controlClass(invalid), 'min-h-20 py-2', !keepCase && UPPERCASE_CLASS, className)

  if (!counted) return <textarea aria-invalid={invalid || undefined} className={classes} {...props} ref={elementRef} />

  return (
    // El contador va debajo, no dentro: dentro tapaba el asa para agrandar y el texto pasaba por debajo.
    <div>
      <textarea
        aria-invalid={invalid || undefined}
        className={classes}
        {...props}
        ref={elementRef}
        aria-describedby={joinIds(props['aria-describedby'], maxId)}
        onChange={(event) => {
          props.onChange?.(event)
          read()
        }}
        onBlur={(event) => {
          props.onBlur?.(event)
          read()
        }}
      />
      <CharCounter id={maxId} length={length} max={max} />
    </div>
  )
}

// Las listas de opciones usan SearchableSelect (./SearchableSelect) en todo el sistema.
