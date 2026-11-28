import { createSlice, type PayloadAction } from '@reduxjs/toolkit'

interface ContentUiState { collapsedPaths: Record<string, boolean> }
const initialState: ContentUiState = { collapsedPaths: {} }

const contentUiSlice = createSlice({
  name: 'contentUi',
  initialState,
  reducers: {
    setBranchCollapsed(state, action: PayloadAction<{ key: string; collapsed: boolean }>) {
      state.collapsedPaths[action.payload.key] = action.payload.collapsed
    },
  },
})

export const { setBranchCollapsed } = contentUiSlice.actions
export const contentUiReducer = contentUiSlice.reducer
