import { useState } from "react";
import { draftOwner, schoolSlug } from "@/multischool/runtime";
import { draftKey } from "@/multischool/sessions";

const read = (key: string | null) => (key ? localStorage.getItem(key) : null) ?? "";

/** 文字草稿按学校、成员与用途分开保存在本机；登出时删除。游客不保存。 */
export function useDraft(name: string) {
  const owner = draftOwner();
  const key = schoolSlug && owner ? draftKey(schoolSlug, owner, name) : null;
  const [state, setState] = useState(() => ({ key, value: read(key) }));
  const value = state.key === key ? state.value : read(key);
  const update = (next: string) => {
    setState({ key, value: next });
    if (!key || draftOwner() !== owner) return;
    if (next) localStorage.setItem(key, next);
    else localStorage.removeItem(key);
  };
  return [value, update] as const;
}
