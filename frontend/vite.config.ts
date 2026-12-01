import { fileURLToPath, URL } from 'node:url'
import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig, type Plugin } from 'vite'

// En desarrollo, /api y /uploads se redirigen a la API .NET: mismo origen => sin CORS
// y la cookie HttpOnly del refresh token funciona sin configuración extra.
const apiTarget = process.env.VITE_API_PROXY_TARGET ?? 'http://localhost:5080'

/**
 * Carpeta del proyecto con la letra de unidad en mayúscula. En Windows, si la terminal abre la
 * carpeta como "d:\..." el build resuelve unos módulos con "d:" y otros con "D:", duplica React
 * en el bundle y la aplicación queda en blanco (sin errores en la consola).
 */
const projectRoot = (() => {
  const dir = fileURLToPath(new URL('.', import.meta.url))
  return /^[a-z]:/.test(dir) ? dir[0]!.toUpperCase() + dir.slice(1) : dir
})()
if (process.platform === 'win32' && /^[a-z]:/.test(process.cwd())) {
  process.chdir(process.cwd()[0]!.toUpperCase() + process.cwd().slice(1))
}

/**
 * Content Security Policy: solo se ejecutan scripts propios (bloquea scripts inyectados / XSS).
 * 'unsafe-inline' en estilos lo requieren las notificaciones (sonner); no permite ejecutar código.
 * Copia en el API (SecurityHeaders.AppCsp), que sirve el build en producción: si cambia, cambiar ambas.
 */
const csp = [
  "default-src 'self'",
  "script-src 'self'",
  "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com",
  "font-src 'self' https://fonts.gstatic.com",
  "img-src 'self' data: blob:",
  "connect-src 'self'",
  // El PDF de "Ver informe" se muestra en un iframe desde un blob.
  "frame-src 'self' blob:",
  "object-src 'none'",
  "base-uri 'self'",
  "form-action 'self'",
]

const securityHeaders = {
  'X-Content-Type-Options': 'nosniff',
  'X-Frame-Options': 'DENY',
  'Referrer-Policy': 'strict-origin-when-cross-origin',
  'Permissions-Policy': 'camera=(), microphone=(), geolocation=(), payment=()',
}

/** Inserta la CSP en el index.html del build de producción (en desarrollo rompería el HMR de Vite). */
function cspMetaTag(): Plugin {
  return {
    name: 'csp-meta-tag',
    apply: 'build',
    transformIndexHtml: () => [
      { tag: 'meta', attrs: { 'http-equiv': 'Content-Security-Policy', content: csp.join('; ') }, injectTo: 'head-prepend' },
    ],
  }
}

export default defineConfig({
  root: projectRoot,
  plugins: [react(), tailwindcss(), cspMetaTag()],
  resolve: {
    alias: { '@': `${projectRoot}src` },
  },
  build: {
    rolldownOptions: {
      output: {
        // Librerías en chunks propios: cambian poco, así el navegador las reutiliza entre despliegues.
        codeSplitting: {
          groups: [
            { name: 'react', test: /node_modules[\\/](react|react-dom|react-router|scheduler)[\\/]/ },
            { name: 'vendor', test: /node_modules[\\/]/ },
          ],
        },
      },
    },
  },
  server: {
    port: 5173,
    // Si el 5173 está ocupado, Vite toma el siguiente puerto libre.
    headers: securityHeaders,
    proxy: {
      '/api': { target: apiTarget },
      '/uploads': { target: apiTarget },
    },
  },
  preview: {
    // "npm run preview" sirve el build con las mismas cabeceras que debe tener producción.
    headers: { ...securityHeaders, 'Content-Security-Policy': [...csp, "frame-ancestors 'none'"].join('; ') },
  },
})
