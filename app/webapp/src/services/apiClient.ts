import type { ApiResponse } from '../types';
import type { SendOptions } from '../multischool/client';
import { schoolRequest } from '../multischool/gateway';
import { BASE_URL, client, schoolSlug } from '../multischool/runtime';

export { BASE_URL };

/** 页面沿用校内路径；具体请求由网关按冻结合同转换。以 /v2/ 开头的路径按原样发送。 */
function send<T>(method: string, path: string, body?: unknown, options: SendOptions = {}): Promise<ApiResponse<T>> {
  if (path.startsWith('/v2/')) return client.json<T>(method, path, { ...options, body });
  if (schoolSlug) return schoolRequest<T>(client, schoolSlug, method, path, body, options);
  throw new Error(`该操作在当前页面不可用: ${method} ${path.split('?')[0]}`);
}

export const apiClient = {
  get: <T>(path: string, options?: SendOptions) => send<T>('GET', path, undefined, options),
  post: <T>(path: string, body?: unknown, options?: SendOptions) => send<T>('POST', path, body, options),
  put: <T>(path: string, body?: unknown, options?: SendOptions) => send<T>('PUT', path, body, options),
  patch: <T>(path: string, body?: unknown, options?: SendOptions) => send<T>('PATCH', path, body, options),
  delete: <T>(path: string, options?: SendOptions) => send<T>('DELETE', path, undefined, options),
  postStream: <T>(path: string, body: FormData, onProgress?: (fraction: number) => void) =>
    send<T>('POST', path, body, { onProgress }),
};
