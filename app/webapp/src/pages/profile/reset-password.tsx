import { Navigate } from "react-router";

/** 旧地址。密码改由平台账号以验证码重置。 */
export default function ResetPasswordPage() {
  return <Navigate to="/forgot-password" replace />;
}
