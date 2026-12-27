import { useEffect, useEffectEvent, useState } from "react";

interface Loaded<T> { key: string; data: T | null; error: unknown }

/** 按 key 载入数据；key 变化或卸载后，旧请求的结果不再写入。key 为 null 时不载入。 */
export function useLoad<T>(key: string | null, load: () => Promise<{ data: T }>) {
  const [state, setState] = useState<Loaded<T> | null>(null);
  const [round, setRound] = useState(0);
  const start = useEffectEvent(load);

  useEffect(() => {
    if (key === null) return;
    let active = true;
    start().then(
      (result) => { if (active) setState({ key, data: result.data, error: null }); },
      (error: unknown) => { if (active && (error as Error).name !== "AbortError") setState({ key, data: null, error }); },
    );
    return () => { active = false; };
  }, [key, round]);

  const current = state?.key === key ? state : null;
  return { data: current?.data ?? null, error: current?.error ?? null, loading: key !== null && !current, reload: () => setRound((r) => r + 1) };
}
