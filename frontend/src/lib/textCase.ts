/**
 * Mayúscula inicial en los datos que se escriben a mano. Solo se cambia la primera letra: el resto
 * queda como se escribió (no se pasa a minúsculas, para no dañar siglas ni apellidos como "McDonald").
 * Copia de TextCase (backend, Application/Common): la API también lo aplica al guardar.
 */
export type TextCase = 'name' | 'sentence'

/** Partículas de los nombres que, fuera del inicio, quedan como se escribieron ("María de los Ángeles"). */
const PARTICLES = new Set(['de', 'del', 'la', 'las', 'los', 'y', 'e'])

/** Mayúscula en la primera letra si va al comienzo (se saltan "¿", "(" o comillas); si empieza con un número, no cambia. */
function upperFirstLetter(text: string) {
  for (let i = 0; i < text.length; i++) {
    const c = text.charAt(i)
    if (/\p{L}/u.test(c)) return c === c.toLocaleUpperCase('es') ? text : text.slice(0, i) + c.toLocaleUpperCase('es') + text.slice(i + 1)
    if (/\p{N}/u.test(c)) return text
  }
  return text
}

/** Nombres y apellidos: "maría josé pérez de la cruz" → "María José Pérez de la Cruz". */
export const nameCase = (value: string) =>
  value
    .split(' ')
    .map((word, index) => (word && (index === 0 || !PARTICLES.has(word.toLowerCase())) ? upperFirstLetter(word) : word))
    .join(' ')

/** Textos (direcciones, lugares, observaciones…): "catia, caracas" → "Catia, caracas". */
export const sentenceCase = (value: string) => upperFirstLetter(value)

export const applyTextCase = (value: string, textCase: TextCase) => (textCase === 'name' ? nameCase(value) : sentenceCase(value))
