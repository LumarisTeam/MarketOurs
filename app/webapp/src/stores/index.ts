import { combineReducers, configureStore } from "@reduxjs/toolkit";
import { onSessionChange } from "../multischool/runtime";
import authReducer, { sessionChanged } from "./authSlice";
import notificationReducer from "./notificationSlice";
import schoolReducer from "./schoolSlice";

const reducer = combineReducers({ auth: authReducer, notification: notificationReducer, school: schoolReducer });

export const store = configureStore({
  // 换号或登出后，除公开的学校信息外不保留上一账号的任何状态。
  reducer: (state: ReturnType<typeof reducer> | undefined, action) =>
    reducer(sessionChanged.match(action) && state ? { school: state.school } as ReturnType<typeof reducer> : state, action),
});

onSessionChange(() => { store.dispatch(sessionChanged()); });

export type RootState = ReturnType<typeof store.getState>;
export type AppDispatch = typeof store.dispatch;
