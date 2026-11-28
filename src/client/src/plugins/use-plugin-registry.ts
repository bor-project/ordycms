import { useContext } from 'react'
import { RegistryContext } from './context.ts'
import type { PluginRegistry } from './types.ts'

export function usePluginRegistry(): PluginRegistry {
  const registry = useContext(RegistryContext)
  if (registry === null) {
    throw new Error('PluginRegistryProvider is required.')
  }
  return registry
}
