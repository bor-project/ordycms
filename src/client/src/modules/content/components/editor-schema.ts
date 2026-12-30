import type { QueryClient } from '@tanstack/react-query'
import { getSchema } from '../api.ts'
import { fieldHistory } from '../fields/api.ts'
import { bindBlueprint } from '../builder/structure.ts'
import { bindFields } from './bind-fields.ts'

export async function getEditorSchema(client: QueryClient, id: string, signal: AbortSignal) {
  const schema = await getSchema(id, signal)
  if (schema.designer?.blueprint) return bindBlueprint(schema)
  return bindFields(schema, async publicId => {
    const history = await client.fetchQuery(fieldHistory(publicId))
    signal.throwIfAborted()
    return history
  })
}
