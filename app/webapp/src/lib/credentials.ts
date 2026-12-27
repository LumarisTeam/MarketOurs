import { DTO_LIMITS } from "./dtoValidation";

export const isAccount = (value: string) => {
  const text = value.trim();
  return text.length <= DTO_LIMITS.userAccountMax && (/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(text) || /^1[3-9]\d{9}$/.test(text));
};

export const isStrongPassword = (value: string) =>
  value.length <= DTO_LIMITS.userPasswordMax && /^(?=.*[a-z])(?=.*[A-Z])(?=.*\d).{6,}$/.test(value);
