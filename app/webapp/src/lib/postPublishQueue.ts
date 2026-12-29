import { useSyncExternalStore } from 'react';
import { onSessionChange } from '@/multischool/runtime';
import { fileService } from '@/services/fileService';
import { compressImages } from '@/services/imageCompression';
import { postService } from '@/services/postService';
import { extractUserMessage } from '@/services/errorCodes';
import { toast } from '@/lib/toast';
import type { PostDto } from '@/types';

export type PendingPostStatus = 'compressing' | 'uploading' | 'publishing' | 'failed';

export interface PendingPostTask {
  id: string;
  title: string;
  content: string;
  tagId: string | null;
  tagName: string | null;
  userId: string;
  files: File[];
  previewUrls: string[];
  uploadedUrls: string[] | null;
  uploadKey?: string;
  postReviewRequired?: boolean;
  status: PendingPostStatus;
  progress: number;
  error: string | null;
  createdAt: number;
}

export interface EnqueuePostPublishInput {
  title: string;
  content: string;
  tagId: string | null;
  tagName?: string | null;
  userId: string;
  files: File[];
  previewUrls: string[];
  postReviewRequired?: boolean;
  successMessage: string;
  pendingReviewMessage: string;
  fallbackErrorMessage: string;
}

interface InternalTask extends PendingPostTask {
  successMessage: string;
  pendingReviewMessage: string;
  fallbackErrorMessage: string;
}

type Listener = () => void;
type PublishedListener = (post: PostDto) => void;

let tasks: InternalTask[] = [];
const listeners = new Set<Listener>();
const publishedListeners = new Set<PublishedListener>();

function emit() {
  for (const listener of listeners) listener();
}

function updateTask(id: string, patch: Partial<InternalTask>) {
  tasks = tasks.map((task) => (task.id === id ? { ...task, ...patch } : task));
  emit();
}

function removeTask(id: string) {
  const target = tasks.find((t) => t.id === id);
  if (!target) return;
  for (const url of target.previewUrls) {
    URL.revokeObjectURL(url);
  }
  tasks = tasks.filter((t) => t.id !== id);
  emit();
}

function clearAllTasks() {
  for (const task of tasks) {
    for (const url of task.previewUrls) {
      URL.revokeObjectURL(url);
    }
  }
  if (tasks.length > 0) {
    tasks = [];
    emit();
  }
}

onSessionChange(() => {
  clearAllTasks();
});

if (typeof window !== 'undefined') {
  window.addEventListener('beforeunload', (event) => {
    const hasActive = tasks.some((t) => t.status !== 'failed');
    if (hasActive) {
      event.preventDefault();
      event.returnValue = '';
    }
  });
}

async function runTask(id: string) {
  const getTask = () => tasks.find((t) => t.id === id);
  const current = getTask();
  if (!current) return;

  try {
    let uploadedUrls = current.uploadedUrls;
    let uploadKey = current.uploadKey;

    if (current.files.length > 0 && !uploadedUrls) {
      updateTask(id, { status: 'compressing', progress: 0, error: null });

      const [keyRes, compressed] = await Promise.all([
        fileService.getUploadKey(),
        compressImages(current.files, {
          quality: 0.75,
          maxWidth: 1920,
          maxHeight: 1920,
        }),
      ]);

      if (!getTask()) return;
      uploadKey = keyRes.data?.key;
      updateTask(id, { status: 'uploading', progress: 0.05, uploadKey });

      const result = await fileService.uploadImagesSmart(
        compressed,
        uploadKey,
        (fraction) => {
          if (getTask()) {
            updateTask(id, { progress: Math.max(0.05, Math.min(1, fraction)) });
          }
        },
      );

      if (!getTask()) return;
      uploadedUrls = result.urls;
      uploadKey = result.uploadKey;
      updateTask(id, { uploadedUrls, uploadKey, progress: 1 });
    }

    const beforePublish = getTask();
    if (!beforePublish) return;
    updateTask(id, { status: 'publishing', progress: 1, error: null });

    const response = await postService.createPost({
      title: beforePublish.title,
      content: beforePublish.content,
      images: uploadedUrls ?? [],
      userId: beforePublish.userId,
      uploadKey,
      tagId: beforePublish.tagId,
    });

    const latest = getTask();
    if (!latest) return;

    const createdPost = response.data;
    const isPendingReview = createdPost ? createdPost.isReview === false : Boolean(latest.postReviewRequired);
    toast.success(isPendingReview ? latest.pendingReviewMessage : latest.successMessage);

    removeTask(id);
    if (createdPost) {
      for (const listener of publishedListeners) listener(createdPost);
    }
  } catch (err: unknown) {
    const latest = getTask();
    if (!latest) return;
    const message = extractUserMessage(err, latest.fallbackErrorMessage);
    updateTask(id, { status: 'failed', error: message });
    toast.error(message);
  }
}

export function enqueuePostPublish(input: EnqueuePostPublishInput): string {
  const id = crypto.randomUUID();
  const task: InternalTask = {
    id,
    title: input.title,
    content: input.content,
    tagId: input.tagId,
    tagName: input.tagName ?? null,
    userId: input.userId,
    files: input.files,
    previewUrls: input.previewUrls,
    uploadedUrls: null,
    postReviewRequired: input.postReviewRequired,
    status: input.files.length > 0 ? 'compressing' : 'publishing',
    progress: 0,
    error: null,
    createdAt: Date.now(),
    successMessage: input.successMessage,
    pendingReviewMessage: input.pendingReviewMessage,
    fallbackErrorMessage: input.fallbackErrorMessage,
  };
  tasks = [task, ...tasks];
  emit();
  void runTask(id);
  return id;
}

export function retryPostPublish(id: string) {
  const task = tasks.find((t) => t.id === id);
  if (!task || task.status !== 'failed') return;
  void runTask(id);
}

export function dismissPostPublish(id: string) {
  removeTask(id);
}

export function onPostPublished(listener: PublishedListener): () => void {
  publishedListeners.add(listener);
  return () => {
    publishedListeners.delete(listener);
  };
}

function subscribe(listener: Listener): () => void {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

function getSnapshot(): PendingPostTask[] {
  return tasks;
}

export function usePendingPosts(): PendingPostTask[] {
  return useSyncExternalStore(subscribe, getSnapshot, getSnapshot);
}
