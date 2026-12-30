import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig, loadEnv, type Plugin } from 'vite'

const api = process.env.API_PROXY_TARGET || 'http://localhost:5100'

function debugBrowser(url?: URL): Plugin {
  return {
    name: 'ordycms-debug',
    configureServer(server) {
      server.middlewares.use('/__ordycms_debug', (_req, res) => {
        res.setHeader('X-OrdyCMS-Debug', '1')
        res.writeHead(204).end()
      })
      const print = server.printUrls
      server.printUrls = () => {
        print()
        console.log('Debug URL: ' + (url?.href ?? server.resolvedUrls?.local[0]))
      }
    },
  }
}

async function hasPreview(port: number) {
  try {
    const response = await fetch('http://127.0.0.1:' + port + '/', { method: 'HEAD', signal: AbortSignal.timeout(1500) })
    return response.headers.get('X-OrdyCMS-Preview') === '1'
  } catch {
    return false
  }
}

export default defineConfig(async ({ mode }) => {
  const debug = mode === 'debug'
  const env = debug ? loadEnv(mode, process.cwd(), 'ORDYCMS_') : {}
  const url = env.ORDYCMS_DEBUG_URL ? new URL(env.ORDYCMS_DEBUG_URL) : undefined
  const port = Number(url?.port || 5173)
  const shared = url && await hasPreview(port)
  let target = api
  if (env.ORDYCMS_PREVIEW_API && !process.env.API_PROXY_TARGET) {
    try {
      await fetch(api + '/api/health', { method: 'HEAD', signal: AbortSignal.timeout(1500) })
    } catch (error) {
      if (!(error instanceof Error) || (error.cause as NodeJS.ErrnoException)?.code !== 'ECONNREFUSED') throw error
      target = env.ORDYCMS_PREVIEW_API
    }
  }

  return {
    plugins: [react(), tailwindcss(), debug && debugBrowser(url)],
    server: {
      host: url ? '127.0.0.1' : 'localhost',
      port: shared ? 5173 : port,
      proxy: {
        '/api': { target, changeOrigin: true },
      },
    },
  }
})
