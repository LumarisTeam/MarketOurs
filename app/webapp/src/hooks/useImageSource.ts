import { useEffect, useState, useSyncExternalStore } from "react";
import { classifyImage } from "@/multischool/images";
import { BASE_URL, images, onSessionChange, schoolSlug, sessionVersion } from "@/multischool/runtime";

/** 把接口返回的图片地址转为可显示的地址。私有附件须携带授权读取，只以内存 Blob 显示。 */
export function useImageSource(src: string | null | undefined): string | undefined {
  const version = useSyncExternalStore(onSessionChange, sessionVersion);
  const target = classifyImage(src, schoolSlug, BASE_URL);
  const path = target.kind === "private" ? target.path : null;
  const id = `${version}:${path}`;
  const [loaded, setLoaded] = useState<{ id: string; url: string } | null>(null);

  useEffect(() => {
    if (!path) return;
    const held = images.acquire(path);
    let active = true;
    held.url.then((url) => { if (active) setLoaded({ id: `${version}:${path}`, url }); }, () => undefined);
    return () => {
      active = false;
      held.release();
    };
  }, [path, version]);

  if (target.kind === "direct") return target.url;
  return loaded?.id === id ? loaded.url : undefined;
}
