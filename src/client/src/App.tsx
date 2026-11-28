import { RouterProvider } from 'react-router/dom'
import { router } from './app/router.tsx'
import { PluginRegistryProvider } from './plugins/index.ts'
import { pluginRegistry } from './plugins/enabled-plugins.ts'

export default function App() {
  return <PluginRegistryProvider registry={pluginRegistry}><RouterProvider router={router} /></PluginRegistryProvider>
}
