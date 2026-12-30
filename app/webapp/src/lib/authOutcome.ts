import type { NavigateFunction } from "react-router";
import { startSession } from "@/multischool/runtime";
import type { AuthOutcome } from "@/services/schoolService";

/** 登录、注册、第三方登录与入校确认的统一去向。入校凭证只放在页面历史状态中，不进入地址或本机存储。 */
export function completeAuth(outcome: AuthOutcome, navigate: NavigateFunction, next: string) {
  if (outcome.status === "Authenticated" && outcome.tokens) {
    startSession(outcome.tokens, outcome.memberId);
    navigate(next, { replace: true });
  } else if (outcome.ticket && (outcome.status === "EnrollmentRequired" || outcome.status === "ReviewPending" || outcome.status === "ReviewRejected")) {
    navigate("/join", { replace: true, state: { ticket: outcome.ticket, joinPolicy: outcome.joinPolicy, review: outcome.status === "EnrollmentRequired" ? undefined : outcome.status, next } });
  } else {
    navigate("/bound-elsewhere", { replace: true, state: { school: outcome.currentSchool } });
  }
}
