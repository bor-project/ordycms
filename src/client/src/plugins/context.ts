import { createContext } from 'react'
import type { PluginRegistry } from './types.ts'

export const RegistryContext = createContext<PluginRegistry | null>(null)
