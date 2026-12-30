import type { JoinPolicy, ReadPolicy } from "@/services/schoolService";
import type { ProvisioningStatus, SchoolStatus } from "@/services/platformService";

export const statusNames: Record<SchoolStatus, string> = { Draft: "筹备", Pilot: "试点", Active: "开放", Suspended: "暂停", Archived: "归档" };
export const statusTone = { Draft: "muted", Pilot: "warn", Active: "good", Suspended: "bad", Archived: "muted" } as const;
export const provisioningNames: Record<ProvisioningStatus, string> = { Pending: "等待初始化", Running: "初始化中", Ready: "已初始化", Failed: "初始化失败" };
export const readOptions: readonly (readonly [ReadPolicy, string])[] = [["Public", "公开可读"], ["MembersOnly", "仅成员可读"]];
export const joinOptions: readonly (readonly [JoinPolicy, string])[] = [
  ["Open", "直接进入"],
  ["InviteOrReview", "审核或邀请"],
  ["Invite", "只能邀请"],
];

// 编辑旧学校时保留其现有策略，避免修改其他设置时意外开放准入。
export function joinOptionsFor(current: JoinPolicy): typeof joinOptions {
  const legacy: Partial<Record<JoinPolicy, string>> = {
    Closed: "暂不开放加入", VerifiedDomain: "校园邮箱加入", CampusSSO: "统一身份认证加入",
  };
  return legacy[current] ? [[current, `${legacy[current]}（原设置）`], ...joinOptions] : joinOptions;
}
export const shorten = (id: string | null) => (id ? id.slice(0, 8) : "—");
