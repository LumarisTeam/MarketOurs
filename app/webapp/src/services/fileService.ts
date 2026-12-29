import { apiClient } from './apiClient';

export interface PresignUploadFileRequest {
  fileName: string;
  contentType: string;
  size: number;
}

export interface PresignedUploadItem {
  id: string;
  uploadUrl: string;
  contentType: string;
}

export interface PresignedUploadResponse {
  supported: boolean;
  confirmToken: string | null;
  items: PresignedUploadItem[];
}

function putFileToPresignedUrl(
  url: string,
  file: File,
  contentType: string,
  onProgress?: (loaded: number) => void,
): Promise<void> {
  return new Promise((resolve, reject) => {
    const xhr = new XMLHttpRequest();
    xhr.open('PUT', url);
    xhr.setRequestHeader('Content-Type', contentType);
    xhr.upload.addEventListener('progress', (event) => {
      if (event.lengthComputable) onProgress?.(event.loaded);
    });
    xhr.onload = () => {
      if (xhr.status >= 200 && xhr.status < 300) {
        onProgress?.(file.size);
        resolve();
      } else {
        reject(new Error(`S3 PUT failed with status ${xhr.status}`));
      }
    };
    xhr.onerror = () => reject(new TypeError('S3 direct upload network/CORS error'));
    xhr.onabort = () => reject(new DOMException('aborted', 'AbortError'));
    xhr.send(file);
  });
}

async function runWithConcurrency<T>(
  items: T[],
  limit: number,
  worker: (item: T, index: number) => Promise<void>,
): Promise<void> {
  let next = 0;
  const runners = Array.from({ length: Math.min(limit, items.length) }, async () => {
    while (next < items.length) {
      const current = next++;
      await worker(items[current], current);
    }
  });
  await Promise.all(runners);
}

export const fileService = {
  getUploadKey: () =>
    apiClient.post<{ key: string; expiresIn: number }>('/File/upload/key'),

  uploadImage: (file: File, key?: string) => {
    const formData = new FormData();
    formData.append('file', file);
    const endpoint = key ? `/File/upload/image?key=${encodeURIComponent(key)}` : '/File/upload/image';
    return apiClient.post<string>(endpoint, formData);
  },

  uploadAvatar: (file: File) => {
    const formData = new FormData();
    formData.append('file', file);
    return apiClient.post<string>('/File/upload/avatar', formData);
  },

  uploadImages: (files: File[], key?: string) => {
    const formData = new FormData();
    files.forEach((file) => formData.append('files', file));
    const endpoint = key ? `/File/upload/images?key=${encodeURIComponent(key)}` : '/File/upload/images';
    return apiClient.post<string[]>(endpoint, formData);
  },

  uploadStream: (
    files: File[],
    key?: string,
    onProgress?: (fraction: number) => void,
  ) => {
    const formData = new FormData();
    files.forEach((file) => formData.append('file', file));
    const endpoint = key ? `/File/upload/stream?key=${encodeURIComponent(key)}` : '/File/upload/stream';
    return apiClient.postStream<string[]>(endpoint, formData, onProgress);
  },

  presignUpload: (files: PresignUploadFileRequest[], key?: string) => {
    const endpoint = key ? `/File/upload/presign?key=${encodeURIComponent(key)}` : '/File/upload/presign';
    return apiClient.post<PresignedUploadResponse>(endpoint, { files });
  },

  confirmPresignedUpload: (confirmToken: string) =>
    apiClient.post<string[]>('/File/upload/confirm', { confirmToken }),

  /**
   * 优先使用 S3 预签名客户端直传（并发 PUT 到 S3 + 后端校验生成缩略图）；
   * 若存储不支持直传、包含 GIF、或 S3 未配置 CORS 导致直传失败，自动无感回退到服务端流式上传。
   */
  uploadImagesSmart: async (
    files: File[],
    key?: string,
    onProgress?: (fraction: number) => void,
  ): Promise<{ urls: string[]; uploadKey?: string }> => {
    if (files.length === 0) return { urls: [], uploadKey: key };

    let activeKey = key;
    const hasGif = files.some((f) => f.name.toLowerCase().endsWith('.gif'));

    if (!hasGif) {
      let ticketConsumed = false;
      try {
        if (!activeKey) {
          activeKey = (await fileService.getUploadKey()).data?.key;
        }
        const presignRes = await fileService.presignUpload(
          files.map((f) => ({
            fileName: f.name,
            contentType: f.type || 'application/octet-stream',
            size: f.size,
          })),
          activeKey,
        );
        const presign = presignRes.data;
        if (presign?.supported && presign.confirmToken && presign.items.length === files.length) {
          ticketConsumed = true;
          const totalBytes = files.reduce((sum, f) => sum + f.size, 0) || 1;
          const loadedBytes = new Array<number>(files.length).fill(0);

          await runWithConcurrency(presign.items, 4, async (item, index) => {
            await putFileToPresignedUrl(
              item.uploadUrl,
              files[index],
              item.contentType,
              (loaded) => {
                loadedBytes[index] = loaded;
                const sum = loadedBytes.reduce((a, b) => a + b, 0);
                // 前 90% 分配给直传 S3，后 10% 分配给服务端校验与缩略图生成
                onProgress?.(Math.min(0.9, (sum / totalBytes) * 0.9));
              },
            );
          });

          onProgress?.(0.92);
          const confirmed = await fileService.confirmPresignedUpload(presign.confirmToken);
          onProgress?.(1);
          return { urls: confirmed.data ?? [], uploadKey: activeKey };
        }
      } catch (err) {
        console.warn('[fileService] S3 direct upload unavailable, falling back to stream:', err);
        if (ticketConsumed) {
          // 预签名阶段已消耗原凭证，回退前重新申请凭证
          activeKey = (await fileService.getUploadKey()).data?.key;
        }
      }
    }

    const res = await fileService.uploadStream(files, activeKey, onProgress);
    return { urls: res.data ?? [], uploadKey: activeKey };
  },
};
