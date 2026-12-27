import React, { useState, useMemo, useCallback } from 'react';
import { useNavigate } from 'react-router';
import { useSelector } from 'react-redux';
import { useTranslation } from 'react-i18next';
import { type RootState } from '@/stores';
import { postService } from '@/services/postService';
import { fileService } from '@/services/fileService';
import { compressImages } from '@/services/imageCompression';
import { extractUserMessage } from '@/services/errorCodes';
import { toast } from '@/lib/toast';
import { useDraft } from '@/hooks/useDraft';
import { ImagePlus, Loader2, Send } from 'lucide-react';
import { DTO_LIMITS, optionalMax, requiredMax } from '@/lib/dtoValidation';
import type { PostTagDto } from '@/types';
import { PostTagBadge } from '@/components/post/PostTagBadge';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Textarea } from '@/components/ui/textarea';
import SortableImageGrid, { type ImageItem } from '@/components/ui/sortable-image-grid';
import { arrayMove } from '@dnd-kit/sortable';

export default function CreatePostPage() {
  const navigate = useNavigate();
  const { t } = useTranslation();
  const { user } = useSelector((state: RootState) => state.auth);
  
  const postReview = useSelector((state: RootState) => state.school.info?.features.postReviewRequired);
  const [title, setTitle] = useDraft('post-title');
  const [content, setContent] = useDraft('post-content');
  const [tagId, setTagId] = useState('');
  const [tags, setTags] = useState<PostTagDto[]>([]);
  const [images, setImages] = useState<File[]>([]);
  const [imagePreviews, setImagePreviews] = useState<string[]>([]);
  const [imageIds, setImageIds] = useState<string[]>([]);
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [uploadProgress, setUploadProgress] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);

  React.useEffect(() => {
    const loadTags = async () => {
      try {
        const response = await postService.getPostTags();
        setTags(response.data ?? []);
      } catch {
        toast.error(t("post.tag_load_failed"));
      }
    };

    void loadTags();
  }, [t]);

  const handleImageChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    if (e.target.files) {
      const newFiles = Array.from(e.target.files);
      setImages((prev) => [...prev, ...newFiles]);
      setImagePreviews((prev) => [...prev, ...newFiles.map((file) => URL.createObjectURL(file))]);
      setImageIds((prev) => [...prev, ...newFiles.map(() => crypto.randomUUID())]);
    }
  };

  const handleRemoveImage = useCallback((itemId: string) => {
    const index = imageIds.indexOf(itemId);
    if (index === -1) return;
    URL.revokeObjectURL(imagePreviews[index]);
    setImages((prev) => prev.filter((_, i) => i !== index));
    setImagePreviews((prev) => prev.filter((_, i) => i !== index));
    setImageIds((prev) => prev.filter((_, i) => i !== index));
  }, [imageIds, imagePreviews]);

  const handleReorderImages = useCallback((fromIndex: number, toIndex: number) => {
    setImages((prev) => arrayMove(prev, fromIndex, toIndex));
    setImagePreviews((prev) => arrayMove(prev, fromIndex, toIndex));
    setImageIds((prev) => arrayMove(prev, fromIndex, toIndex));
  }, []);

  const imageItems: ImageItem[] = useMemo(() =>
    imageIds.map((id, i) => ({
      id,
      type: 'new' as const,
      url: imagePreviews[i] ?? '',
      file: images[i],
    })),
    [imageIds, imagePreviews, images]
  );

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    const titleError = requiredMax(
      title,
      DTO_LIMITS.postTitleMax,
      t('post.error_empty'),
      `标题长度不能超过 ${DTO_LIMITS.postTitleMax} 位`,
    );
    const contentError = optionalMax(
      content,
      DTO_LIMITS.postContentMax,
      `内容长度不能超过 ${DTO_LIMITS.postContentMax} 位`,
    );
    const bodyError = !content.trim() && images.length === 0
      ? t('post.content_or_image_required')
      : null;
    if (titleError || contentError || bodyError) {
      setError(titleError || contentError || bodyError);
      return;
    }

    setIsSubmitting(true);
    setError(null);

    try {
      // 1. Request an upload key to bind images to the post
      let uploadKey: string | undefined;
      if (images.length > 0) {
        const keyResponse = await fileService.getUploadKey();
        uploadKey = keyResponse.data?.key;
      }

      // 2. Compress images to WebP, then upload with the key
      const compressed = await compressImages(images, {
        quality: 0.75,
        maxWidth: 1920,
        maxHeight: 1920,
      });
      const uploadedImageUrls = compressed.length > 0
        ? (await fileService.uploadStream(compressed, uploadKey, setUploadProgress)).data ?? []
        : [];

      // 3. Create post with image URLs and upload key
      await postService.createPost({
        title,
        content,
        images: uploadedImageUrls,
        userId: user?.id || '',
        uploadKey,
        tagId: tagId || null,
      });

      setTitle('');
      setContent('');
      toast.success(t(postReview ? "school.post_pending" : "post.created"));
      navigate('/');
    } catch (err: unknown) {
      setError(extractUserMessage(err, t('post.error_create_failed')));
    } finally {
      setIsSubmitting(false);
      setUploadProgress(null);
    }
  };

  return (
    <div className="container max-w-2xl mx-auto px-4">
      <div className="glass rounded-3xl p-6 md:p-8 space-y-6">
        <div className="space-y-2">
          <h1 className="text-3xl font-bold tracking-tight">{t('post.create_title')}</h1>
          <p className="text-muted-foreground">{t('post.create_desc')}</p>
        </div>

        <form onSubmit={handleSubmit} className="space-y-6">
          <div className="space-y-2">
            <label htmlFor="title" className="text-sm font-medium leading-none peer-disabled:cursor-not-allowed peer-disabled:opacity-70">
              {t('post.title_label')}
            </label>
            <Input
              id="title"
              type="text"
              value={title}
              onChange={(e) => setTitle(e.target.value)}
              placeholder={t('post.title_placeholder')}
              maxLength={DTO_LIMITS.postTitleMax}
              className="h-12 rounded-2xl"
              required
            />
          </div>

          <div className="space-y-2">
            <label htmlFor="content" className="text-sm font-medium leading-none">
              {t('post.content_label')}
            </label>
            <Textarea
              id="content"
              value={content}
              onChange={(e) => setContent(e.target.value)}
              placeholder={t('post.content_placeholder')}
              maxLength={DTO_LIMITS.postContentMax}
              className="min-h-[200px] rounded-2xl resize-none"
            />
          </div>

          <div className="space-y-2">
            <label htmlFor="tag" className="text-sm font-medium leading-none">
              {t('post.tag_label')}
            </label>
            <select
              id="tag"
              value={tagId}
              onChange={(e) => setTagId(e.target.value)}
              className="flex h-12 w-full rounded-2xl border border-input bg-background/50 px-4 py-2 text-sm ring-offset-background focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary/20 focus-visible:border-primary transition-all"
            >
              <option value="">{t('post.tag_none')}</option>
              {tags.map((tag) => (
                <option key={tag.id} value={tag.id}>
                  {tag.name}
                </option>
              ))}
            </select>
            {tagId ? (
              <PostTagBadge tag={tags.find((tag) => tag.id === tagId)} fallback={t('post.tag_label')} clickable={false} />
            ) : null}
          </div>

          <div className="space-y-3">
            <label className="text-sm font-medium leading-none">{t('post.add_images')}</label>
            <SortableImageGrid
              items={imageItems}
              onReorder={handleReorderImages}
              onRemove={handleRemoveImage}
              disabled={isSubmitting}
            />
            <label className="flex flex-col items-center justify-center aspect-square max-w-[120px] rounded-2xl border-2 border-dashed border-muted-foreground/25 hover:border-primary/50 hover:bg-primary/5 transition-all cursor-pointer">
              <ImagePlus size={24} className="text-muted-foreground mb-2" />
              <span className="text-xs text-muted-foreground">{t('post.upload_image')}</span>
              <input
                type="file"
                accept="image/*"
                multiple
                onChange={handleImageChange}
                className="hidden"
              />
            </label>
          </div>

          {uploadProgress !== null && (
            <div className="space-y-2 animate-in fade-in slide-in-from-top-2 duration-200">
              <div className="flex items-center justify-between text-sm">
                <span className="text-muted-foreground">{t('post.uploading')}</span>
                <span className="font-medium tabular-nums">{Math.round(uploadProgress * 100)}%</span>
              </div>
              <div className="w-full h-2 rounded-full bg-secondary overflow-hidden">
                <div
                  className="h-full rounded-full bg-primary transition-all duration-300 ease-out"
                  style={{ width: `${uploadProgress * 100}%` }}
                />
              </div>
            </div>
          )}

          {error && (
            <div className="p-4 rounded-2xl bg-destructive/10 text-destructive text-sm font-medium animate-in fade-in slide-in-from-top-2 duration-200">
              {error}
            </div>
          )}

          <div className="flex gap-4 pt-4">
            <Button
              type="button"
              variant="outline"
              onClick={() => navigate(-1)}
              disabled={isSubmitting}
              className="flex-1 h-12 rounded-2xl"
            >
              {t('post.cancel')}
            </Button>
            <Button
              type="submit"
              disabled={isSubmitting}
              size="lg"
              className="flex-[2] h-12 rounded-2xl font-semibold shadow-md shadow-primary/20 gap-2"
            >
              {isSubmitting ? (
                <>
                  <Loader2 size={20} className="animate-spin" />
                  <span>{t('post.submitting')}</span>
                </>
              ) : (
                <>
                  <Send size={18} />
                  <span>{t('post.submit')}</span>
                </>
              )}
            </Button>
          </div>
        </form>
      </div>
    </div>
  );
}
