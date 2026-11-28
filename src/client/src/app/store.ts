import { configureStore } from '@reduxjs/toolkit'
import { contentUiReducer } from '../modules/content/content-ui-slice.ts'

export const store = configureStore({
  reducer: { contentUi: contentUiReducer },
})

export type RootState = ReturnType<typeof store.getState>
export type AppDispatch = typeof store.dispatch
