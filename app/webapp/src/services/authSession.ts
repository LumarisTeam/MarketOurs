/** 会话令牌只由多学校运行时读写；页面只需知道是否已登录。 */
import { scope, sessions } from "../multischool/runtime";

export { endSession, startSession } from "../multischool/runtime";
export const hasSession = () => sessions.read(scope) !== null;
