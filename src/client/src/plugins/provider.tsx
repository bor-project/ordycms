import type { PropsWithChildren } from 'react'
import { RegistryContext } from './context.ts'
import type { PluginRegistry } from './types.ts'

export function PluginRegistryProvider({ registry, children }: PropsWithChildren<{ registry: PluginRegistry }>) {
  return <RegistryContext.Provider value={registry}>{children}</RegistryContext.Provider>
}
