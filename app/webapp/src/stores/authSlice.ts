import { createSlice, type PayloadAction } from "@reduxjs/toolkit";
import type { UserDto } from "../types";
import { hasSession } from "../services/authSession";

interface AuthState {
  /** 当前学校的成员资料，只存在于内存。 */
  user: UserDto | null;
  isAuthenticated: boolean;
  isHydrated: boolean;
}

const initialState = (): AuthState => ({ user: null, isAuthenticated: hasSession(), isHydrated: !hasSession() });

export const authSlice = createSlice({
  name: "auth",
  initialState,
  reducers: {
    setUser: (state, action: PayloadAction<UserDto>) => {
      state.user = action.payload;
      state.isAuthenticated = true;
      state.isHydrated = true;
    },
    /** 会话变化后重置；登出时整个 store 一并清空，见 stores/index.ts。 */
    sessionChanged: () => initialState(),
    markHydrated: (state) => {
      state.isHydrated = true;
    },
  },
});

export const { setUser, sessionChanged, markHydrated } = authSlice.actions;
export default authSlice.reducer;
