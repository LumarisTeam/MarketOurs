import 'dart:io';

import 'package:feedback_sdk/feedback_sdk.dart';
import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter/rendering.dart';
import 'package:image_picker/image_picker.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:mobile_app/l10n/app_localizations.dart';

import '../../components/cover_image.dart';
import '../../school/school_strings.dart';

/// 匿名反馈表单页：描述 + 联系方式 + 图片（≤6）+ 字数统计 + 提交。
class FeedbackScreen extends StatefulWidget {
  const FeedbackScreen({super.key});

  @override
  State<FeedbackScreen> createState() => _FeedbackScreenState();
}

class _FeedbackScreenState extends State<FeedbackScreen> {
  final _contentController = TextEditingController();
  final _contactController = TextEditingController();
  final _imagePicker = ImagePicker();
  final List<XFile> _images = [];

  bool _submitting = false;
  int _contentLength = 0;

  /// 幂等 request_id：同一份内容重试时复用，内容变更时重置。
  String? _requestId;

  FeedbackConfig get _config => FeedbackSdk.instance.config;

  @override
  void dispose() {
    _contentController.dispose();
    _contactController.dispose();
    super.dispose();
  }

  void _markDirty() => _requestId = null;

  Future<void> _pickImages() async {
    final l10n = AppLocalizations.of(context);
    final remaining = _config.maxImageCount - _images.length;
    if (remaining <= 0) {
      await McFeedback.showError(context, message: l10n.feedbackImageTooMany);
      return;
    }

    try {
      final picked = await _imagePicker.pickMultiImage();
      if (picked.isEmpty || !mounted) return;
      setState(() {
        _images.addAll(picked.take(remaining));
        _requestId = null;
      });
      // 一次选超了会静默截断，这里补一句提示，避免用户困惑「怎么少了几张」。
      if (picked.length > remaining) {
        await McFeedback.showError(context, message: l10n.feedbackImageTooMany);
      }
    } catch (_) {
      if (!mounted) return;
      await McFeedback.showError(
        context,
        message: l10n.feedbackPickImageFailed,
      );
    }
  }

  void _removeImage(int index) {
    setState(() {
      _images.removeAt(index);
      _requestId = null;
    });
  }

  Future<void> _submit() async {
    final l10n = AppLocalizations.of(context);
    final content = _contentController.text.trim();
    final contact = _contactController.text.trim();

    if (content.isEmpty) {
      await McFeedback.showError(
        context,
        message: l10n.feedbackContentRequired,
      );
      return;
    }
    if (contact.isEmpty) {
      await McFeedback.showError(
        context,
        message: l10n.feedbackContactRequired,
      );
      return;
    }

    setState(() => _submitting = true);
    try {
      // 三段式上传每张图片，收集 attachment_id。
      final attachmentIds = <int>[];
      for (final file in _images) {
        final bytes = await file.readAsBytes();
        attachmentIds.add(
          await FeedbackSdk.instance.uploadImage(
            filename: file.name,
            raw: bytes,
          ),
        );
      }

      // 复用同一 request_id 保证失败重试幂等。
      _requestId ??= FeedbackSdk.instance.newRequestId();
      await FeedbackSdk.instance.submit(
        content: content,
        contact: contact,
        attachmentIds: attachmentIds,
        page: 'FeedbackScreen',
        requestId: _requestId,
      );

      if (!mounted) return;
      await McFeedback.showSuccess(
        context,
        message: l10n.feedbackSubmitSuccess,
      );
      if (!mounted) return;
      Navigator.of(context).pop();
    } on FeedbackException catch (e) {
      if (!mounted) return;
      setState(() => _submitting = false);
      await McFeedback.showError(context, message: e.userMessage);
    } catch (e) {
      if (!mounted) return;
      setState(() => _submitting = false);
      await McFeedback.showError(
        context,
        message: FeedbackApi.toFeedback(e).userMessage,
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);

    return McPageScaffold(
      title: l10n.feedbackTitle,
      navigationBarStyle: McNavigationBarStyle.compact,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Padding(
            padding: const EdgeInsets.symmetric(horizontal: McSpacing.md),
            child: Text(
              l10n.feedbackSubtitle,
              style: McTextStyles.footnote(context),
            ),
          ),
          Padding(
            padding: const EdgeInsets.symmetric(horizontal: McSpacing.md),
            child: Text(
              '${SchoolStrings.of(context).feedbackSchool}${_config.school}',
              key: const ValueKey('feedback-school'),
              style: McTextStyles.footnote(context),
            ),
          ),
          const SizedBox(height: McSpacing.xl),
          McFormSection(
            header: _fieldLabel(
              context,
              l10n.feedbackContentLabel,
              required: true,
            ),
            footer: Align(
              alignment: Alignment.centerRight,
              child: Text('$_contentLength/${_config.maxContentLength}'),
            ),
            children: [
              _RevealBelowBar(
                child: McField.text(
                  controller: _contentController,
                  placeholder: l10n.feedbackContentPlaceholder,
                  minLines: 5,
                  maxLines: 6,
                  maxLength: _config.maxContentLength,
                  onChanged: (v) => setState(() {
                    _contentLength = v.length;
                    _requestId = null;
                  }),
                ),
              ),
            ],
          ),
          const SizedBox(height: McSpacing.xl),
          McFormSection(
            header: _fieldLabel(
              context,
              l10n.feedbackContactLabel,
              required: true,
            ),
            children: [
              _RevealBelowBar(
                child: McField.text(
                  controller: _contactController,
                  placeholder: l10n.feedbackContactPlaceholder,
                  maxLength: _config.maxContactLength,
                  onChanged: (_) => _markDirty(),
                ),
              ),
            ],
          ),
          const SizedBox(height: McSpacing.xl),
          McSection(
            header: _fieldLabel(context, l10n.feedbackImagesLabel),
            children: [
              Padding(
                padding: const EdgeInsets.all(McSpacing.md),
                child: _buildImageGrid(context),
              ),
            ],
          ),
          const SizedBox(height: McSpacing.xl),
          McButton.primary(
            onPressed: _submitting ? null : _submit,
            loading: _submitting,
            expand: true,
            child: Text(_submitting ? l10n.feedbackSubmitting : l10n.submit),
          ),
        ],
      ),
    );
  }

  Widget _fieldLabel(
    BuildContext context,
    String text, {
    bool required = false,
  }) {
    return Text.rich(
      TextSpan(
        text: text,
        children: [
          if (required)
            TextSpan(
              text: ' *',
              style: TextStyle(color: context.mc.destructive),
            ),
        ],
      ),
    );
  }

  Widget _buildImageGrid(BuildContext context) {
    return Wrap(
      spacing: McSpacing.xs,
      runSpacing: McSpacing.xs,
      children: [
        for (var i = 0; i < _images.length; i++) _buildImageThumb(context, i),
        if (_images.length < _config.maxImageCount) _buildAddTile(context),
      ],
    );
  }

  Widget _buildAddTile(BuildContext context) {
    return CupertinoButton(
      padding: EdgeInsets.zero,
      minimumSize: Size.zero,
      onPressed: _pickImages,
      child: Container(
        width: 88,
        height: 88,
        padding: const EdgeInsets.all(McSpacing.xxs),
        decoration: context.mc.mutedDecoration(radius: McRadii.lg),
        child: Column(
          mainAxisAlignment: MainAxisAlignment.center,
          children: [
            Icon(CupertinoIcons.plus, color: context.mc.primary),
            const SizedBox(height: McSpacing.xxs),
            Flexible(
              child: Text(
                AppLocalizations.of(context).feedbackAddImage,
                textAlign: TextAlign.center,
                overflow: TextOverflow.ellipsis,
                maxLines: 2,
                style: McTextStyles.label(context),
              ),
            ),
          ],
        ),
      ),
    );
  }

  Widget _buildImageThumb(BuildContext context, int index) {
    return Stack(
      children: [
        ClipRRect(
          borderRadius: BorderRadius.circular(McRadii.lg),
          child: Image(
            image: CoverImage.square(
              FileImage(File(_images[index].path)),
              88,
              MediaQuery.devicePixelRatioOf(context),
            ),
            width: 88,
            height: 88,
            fit: BoxFit.cover,
          ),
        ),
        Positioned(
          top: 4,
          right: 4,
          child: GestureDetector(
            onTap: () => _removeImage(index),
            child: Container(
              padding: const EdgeInsets.all(3),
              decoration: const BoxDecoration(
                color: Color(0xCC000000),
                shape: BoxShape.circle,
              ),
              child: const Icon(
                CupertinoIcons.xmark,
                size: 12,
                color: CupertinoColors.white,
              ),
            ),
          ),
        ),
      ],
    );
  }
}

/// Scrolls the cursor out from under the app bar, which covers the top of the
/// page's scroll view.
class _RevealBelowBar extends SingleChildRenderObjectWidget {
  const _RevealBelowBar({required Widget super.child});

  @override
  RenderObject createRenderObject(BuildContext context) =>
      _RenderRevealBelowBar(MediaQuery.paddingOf(context).top);

  @override
  void updateRenderObject(
    BuildContext context,
    _RenderRevealBelowBar renderObject,
  ) {
    renderObject.barHeight = MediaQuery.paddingOf(context).top;
  }
}

class _RenderRevealBelowBar extends RenderProxyBox {
  _RenderRevealBelowBar(this.barHeight);

  double barHeight;

  @override
  void showOnScreen({
    RenderObject? descendant,
    Rect? rect,
    Duration duration = Duration.zero,
    Curve curve = Curves.ease,
  }) {
    final target = descendant ?? this;
    final local = MatrixUtils.transformRect(
      target.getTransformTo(this),
      rect ?? target.paintBounds,
    );
    super.showOnScreen(
      descendant: this,
      rect: Rect.fromLTRB(
        local.left,
        local.top - barHeight,
        local.right,
        local.bottom,
      ),
      duration: duration,
      curve: curve,
    );
  }
}
