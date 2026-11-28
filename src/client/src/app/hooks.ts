import { useDispatch, useSelector, useStore } from 'react-redux'
import type { AppDispatch, RootState } from './store.ts'
import type { store } from './store.ts'

export const useAppDispatch = useDispatch.withTypes<AppDispatch>()
export const useAppSelector = useSelector.withTypes<RootState>()
export const useAppStore = useStore.withTypes<typeof store>()
