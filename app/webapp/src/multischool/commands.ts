/**
 * 平台命令的幂等键。结果不明（断网、5xx）时，相同内容的重试沿用原键，服务端不会重复执行；
 * 得到明确结果后换新键。
 */
export class CommandKeys {
  private readonly keys = new Map<string, string>();
  private readonly create: () => string;

  constructor(create: () => string = () => globalThis.crypto.randomUUID()) {
    this.create = create;
  }

  async run<T>(name: string, payload: unknown, action: (key: string) => Promise<T>): Promise<T> {
    const signature = `${name}:${JSON.stringify(payload)}`;
    const key = this.keys.get(signature) ?? this.create();
    this.keys.set(signature, key);
    try {
      const result = await action(key);
      this.keys.delete(signature);
      return result;
    } catch (error) {
      const status = (error as { status?: number } | null)?.status ?? 0;
      if (status >= 400 && status < 500 && status !== 429) this.keys.delete(signature);
      throw error;
    }
  }
}
