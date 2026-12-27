import { createAsyncThunk, createSlice } from "@reduxjs/toolkit";
import { errorCodeOf } from "../services/errorCodes";
import { schoolService, type SchoolInfo } from "../services/schoolService";

interface SchoolState {
  info: SchoolInfo | null;
  /** 0 表示尚未失败；8004 为离线。 */
  errorCode: number;
}

const initialState: SchoolState = { info: null, errorCode: 0 };

export const loadSchool = createAsyncThunk("school/load", async (_: void, { rejectWithValue }) => {
  try {
    return (await schoolService.info()).data;
  } catch (error) {
    return rejectWithValue(errorCodeOf(error));
  }
});

const schoolSlice = createSlice({
  name: "school",
  initialState,
  reducers: {},
  extraReducers: (builder) => {
    builder
      .addCase(loadSchool.fulfilled, (_state, action) => ({ info: action.payload, errorCode: 0 }))
      .addCase(loadSchool.rejected, (state, action) => {
        state.errorCode = (action.payload as number) || 8000;
      });
  },
});

export default schoolSlice.reducer;
