import { useState, useRef, useEffect, useCallback } from "react";
import { authService, type CaptchaChallenge, type CaptchaScene } from "@/services/authService";
import { Loader2, ChevronRight, RefreshCw } from "lucide-react";

interface SliderCaptchaProps {
  scene: CaptchaScene;
  account: string;
  onVerify: (token: string) => void;
  onCancel: () => void;
}

const DISPLAY_WIDTH = 280;

function toImageDataUri(raw: string): string {
  if (raw.startsWith("data:")) return raw;
  if (raw.startsWith("/9j/")) return `data:image/jpeg;base64,${raw}`;
  if (raw.startsWith("UklGR")) return `data:image/webp;base64,${raw}`;
  return `data:image/png;base64,${raw}`;
}

export function SliderCaptcha({ scene, account, onVerify, onCancel }: SliderCaptchaProps) {
  const [challenge, setChallenge] = useState<CaptchaChallenge | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [sliderValue, setSliderValue] = useState(0);
  const [verifying, setVerifying] = useState(false);
  const drag = useRef<{ startX: number; offset: number; pointerId: number; travel: number } | null>(null);
  const mounted = useRef(false);
  const channel = account.includes("@") ? "email" : "sms";
  const width = challenge?.width ?? 300;
  const height = challenge?.height ?? 160;
  const maxOffset = width - (challenge?.puzzleWidth ?? 0);

  const fetchChallenge = useCallback(async (message = "", signal?: AbortSignal) => {
    setLoading(true);
    setError(message);
    setChallenge(null);
    setSliderValue(0);
    drag.current = null;
    try {
      const res = await authService.getCaptchaChallenge(scene, channel, signal);
      if (!res.data) throw new Error("Missing challenge");
      if (!signal?.aborted && mounted.current) setChallenge(res.data);
    } catch {
      if (!signal?.aborted && mounted.current) setError("获取验证失败，请重试");
    } finally {
      if (!signal?.aborted && mounted.current) setLoading(false);
    }
  }, [channel, scene]);

  useEffect(() => {
    mounted.current = true;
    const controller = new AbortController();
    void fetchChallenge("", controller.signal);
    return () => {
      mounted.current = false;
      controller.abort();
    };
  }, [fetchChallenge]);

  const handlePointerDown = (e: React.PointerEvent<HTMLDivElement>) => {
    if (verifying || drag.current || e.button !== 0) return;
    e.preventDefault();
    const travel = (e.currentTarget.parentElement?.clientWidth ?? DISPLAY_WIDTH) - 48;
    drag.current = { startX: e.clientX, offset: sliderValue, pointerId: e.pointerId, travel: Math.max(1, travel) };
    e.currentTarget.setPointerCapture(e.pointerId);
  };

  const getOffset = (clientX: number, start: { startX: number; offset: number; travel: number }) => {
    const delta = (clientX - start.startX) * maxOffset / start.travel;
    return Math.max(0, Math.min(start.offset + delta, maxOffset));
  };

  const handlePointerMove = (e: React.PointerEvent<HTMLDivElement>) => {
    if (drag.current?.pointerId !== e.pointerId) return;
    setSliderValue(getOffset(e.clientX, drag.current));
  };

  const handlePointerUp = async (e: React.PointerEvent<HTMLDivElement>) => {
    if (drag.current?.pointerId !== e.pointerId || !challenge) return;
    const offset = getOffset(e.clientX, drag.current);
    drag.current = null;
    if (offset < 2) {
      setSliderValue(0);
      return;
    }

    setSliderValue(offset);
    setVerifying(true);
    try {
      const res = await authService.verifyCaptcha({
        token: challenge.token,
        x: Math.round(offset),
        scene,
        channel,
      });
      if (!res.data) throw new Error("Missing proof");
      if (mounted.current) onVerify(res.data);
    } catch (err) {
      if (mounted.current) {
        await fetchChallenge(err instanceof Error ? err.message : "验证失败，请重试");
      }
    } finally {
      if (mounted.current) setVerifying(false);
    }
  };

  const progress = maxOffset > 0 ? sliderValue / maxOffset : 0;
  const knobLeft = `calc(${progress * 100}% - ${progress * 48}px)`;

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 backdrop-blur-sm" onClick={onCancel}>
      <div
        className="glass-card rounded-3xl p-6 space-y-5 animate-in fade-in zoom-in-95 duration-300"
        style={{ width: `min(${DISPLAY_WIDTH + 48}px, calc(100vw - 24px))` }}
        onClick={(e) => e.stopPropagation()}
      >
        <div className="text-center space-y-1">
          <h3 className="text-lg font-semibold">请完成验证</h3>
          <p className="text-xs text-muted-foreground">拖动滑块使拼图对齐</p>
        </div>

        {error && (
          <div className="rounded-2xl bg-destructive/10 px-3 py-2 text-xs font-medium text-destructive text-center">
            {error}
          </div>
        )}

        {loading ? (
          <div className="flex items-center justify-center py-10">
            <Loader2 className="animate-spin text-muted-foreground" size={28} />
          </div>
        ) : challenge ? (
          <>
            <div
              className="relative overflow-hidden rounded-xl"
              style={{ aspectRatio: width / height }}
            >
              <img
                alt=""
                draggable={false}
                className="block h-full w-full"
                src={toImageDataUri(challenge.backgroundImage)}
              />
              <img
                alt=""
                draggable={false}
                className="pointer-events-none absolute"
                src={toImageDataUri(challenge.puzzleImage)}
                style={{
                  left: `${sliderValue / width * 100}%`,
                  top: `${challenge.puzzleY / height * 100}%`,
                  width: `${challenge.puzzleWidth / width * 100}%`,
                  height: `${challenge.puzzleHeight / height * 100}%`,
                }}
              />
            </div>

            <div className="space-y-3">
              <div className="relative h-12 rounded-2xl bg-muted/60 overflow-hidden select-none touch-none">
                <div
                  className="absolute inset-y-0 left-0 bg-primary/20 rounded-2xl transition-all duration-75"
                  style={{ width: `${(progress * 100).toFixed(0)}%` }}
                />
                <div
                  className="absolute top-0 rounded-2xl h-12 w-12 bg-primary flex items-center justify-center cursor-grab active:cursor-grabbing shadow-md"
                  style={{ left: knobLeft }}
                  onPointerDown={handlePointerDown}
                  onPointerMove={handlePointerMove}
                  onPointerUp={handlePointerUp}
                  onPointerCancel={() => {
                    drag.current = null;
                    setSliderValue(0);
                  }}
                >
                  {verifying ? (
                    <Loader2 className="animate-spin text-primary-foreground" size={18} />
                  ) : (
                    <ChevronRight className="text-primary-foreground" size={20} />
                  )}
                </div>
                {!verifying && (
                  <span className="absolute inset-0 flex items-center justify-center text-xs text-muted-foreground font-medium pointer-events-none">
                    拖动滑块完成拼图
                  </span>
                )}
              </div>
            </div>
          </>
        ) : null}
        <div className="flex gap-2">
          <button
            type="button"
            onClick={() => void fetchChallenge()}
            disabled={loading || verifying}
            className="flex-1 flex items-center justify-center gap-1.5 rounded-xl py-2 text-xs font-medium text-muted-foreground hover:bg-muted transition-colors"
          >
            <RefreshCw size={14} />
            刷新
          </button>
          <button
            type="button"
            onClick={onCancel}
            className="flex-1 rounded-xl py-2 text-xs font-medium text-muted-foreground hover:bg-muted transition-colors"
          >
            取消
          </button>
        </div>
      </div>
    </div>
  );
}
