import 'dart:math' as math;
import 'dart:ui' show PointerDeviceKind;

import 'package:cached_network_image/cached_network_image.dart';
import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../pages/post/image_viewer_screen.dart';
import '../school/school_image.dart';
import '../services/image_cache_manager.dart';

/// Displays post images in a Threads-style horizontally scrollable media strip.
///
/// A single image renders as a rounded standalone card aligned to the leading
/// edge of [padding]. Multiple images render in a uniform-height horizontal
/// strip so the next photo peeks in and scrolls to both edges of its parent.
class PostImageGrid extends StatelessWidget {
  const PostImageGrid({
    super.key,
    required this.images,
    this.enableViewer = true,
    this.compact = false,
    this.padding = EdgeInsets.zero,
    this.heroTagPrefix = 'image_',
  });

  final List<String> images;
  final bool enableViewer;
  final bool compact;

  /// Padding applied to the single-image alignment or the horizontal scroll
  /// list so full-bleed rows can align the first image with the post text.
  final EdgeInsets padding;

  /// Prefix used to build unique [Hero] tags per gallery instance.
  final String heroTagPrefix;

  Object _heroTag(int index, String url) => '$heroTagPrefix${index}_$url';

  void _openViewer(BuildContext context, int index) {
    Navigator.of(context).push(
      CupertinoPageRoute<void>(
        fullscreenDialog: true,
        builder: (_) => ImageViewerScreen(
          images: images,
          initialIndex: index,
          heroTagBuilder: _heroTag,
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    if (images.isEmpty) return const SizedBox.shrink();

    return LayoutBuilder(
      builder: (context, constraints) {
        final availableWidth = constraints.hasBoundedWidth
            ? constraints.maxWidth
            : MediaQuery.sizeOf(context).width;

        if (images.length == 1) {
          final contentWidth = (availableWidth - padding.horizontal).clamp(
            120.0,
            double.infinity,
          );
          return Padding(
            padding: padding,
            child: Align(
              alignment: Alignment.centerLeft,
              child: _SingleThreadImage(
                url: images.first,
                maxWidth: contentWidth,
                compact: compact,
                enableViewer: enableViewer,
                heroTag: _heroTag(0, images.first),
                onTap: () => _openViewer(context, 0),
              ),
            ),
          );
        }

        final stripHeight = compact ? 220.0 : 260.0;
        const spacing = 8.0;
        final contentWidth = (availableWidth - padding.horizontal).clamp(
          160.0,
          double.infinity,
        );
        final minItemWidth = stripHeight * 0.65;
        final maxItemWidth = math.max(
          minItemWidth,
          math.min(stripHeight * 1.35, contentWidth * 0.82),
        );

        return SizedBox(
          height: stripHeight,
          child: ScrollConfiguration(
            behavior: const _ThreadCarouselScrollBehavior(),
            child: ListView.separated(
              key: const ValueKey('post-image-carousel'),
              scrollDirection: Axis.horizontal,
              padding: padding,
              physics: const BouncingScrollPhysics(
                parent: AlwaysScrollableScrollPhysics(),
              ),
              itemCount: images.length,
              separatorBuilder: (_, _) => const SizedBox(width: spacing),
              itemBuilder: (context, index) {
                final url = images[index];
                return _CarouselThreadImage(
                  url: url,
                  height: stripHeight,
                  minWidth: minItemWidth,
                  maxWidth: maxItemWidth,
                  enableViewer: enableViewer,
                  heroTag: _heroTag(index, url),
                  onTap: () => _openViewer(context, index),
                );
              },
            ),
          ),
        );
      },
    );
  }
}

class _ImageAspectRatioCache {
  static const int _maxEntries = 300;
  static final Map<String, double> _ratios = <String, double>{};

  static double? get(String url) => _ratios[url];

  static void put(String url, double ratio) {
    if (!ratio.isFinite || ratio <= 0) return;
    if (_ratios.length >= _maxEntries && !_ratios.containsKey(url)) {
      _ratios.remove(_ratios.keys.first);
    }
    _ratios[url] = ratio;
  }
}

class _SingleThreadImage extends StatefulWidget {
  const _SingleThreadImage({
    required this.url,
    required this.maxWidth,
    required this.compact,
    required this.enableViewer,
    required this.heroTag,
    required this.onTap,
  });

  final String url;
  final double maxWidth;
  final bool compact;
  final bool enableViewer;
  final Object heroTag;
  final VoidCallback onTap;

  @override
  State<_SingleThreadImage> createState() => _SingleThreadImageState();
}

class _SingleThreadImageState extends State<_SingleThreadImage> {
  double? _aspectRatio;

  @override
  void initState() {
    super.initState();
    _aspectRatio = _ImageAspectRatioCache.get(widget.url);
  }

  @override
  void didUpdateWidget(covariant _SingleThreadImage oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.url != widget.url) {
      _aspectRatio = _ImageAspectRatioCache.get(widget.url);
    }
  }

  void _handleAspectRatioResolved(double ratio) {
    if (!mounted) return;
    if (_aspectRatio != null && (_aspectRatio! - ratio).abs() < 0.01) return;
    setState(() => _aspectRatio = ratio);
  }

  @override
  Widget build(BuildContext context) {
    final clampedRatio = (_aspectRatio ?? (4 / 3)).clamp(0.68, 1.8);
    final cappedMaxWidth = math.min(
      widget.maxWidth,
      widget.compact ? 310.0 : 480.0,
    );
    final maxHeight = widget.compact ? 260.0 : 340.0;

    double width;
    double height;
    if (clampedRatio >= 1.0) {
      width = cappedMaxWidth;
      height = (width / clampedRatio).clamp(140.0, maxHeight);
      width = math.min(cappedMaxWidth, height * clampedRatio);
    } else {
      height = maxHeight;
      width = (height * clampedRatio).clamp(120.0, cappedMaxWidth);
      height = math.min(maxHeight, width / clampedRatio);
    }

    final reduceMotion = McMotion.reduceMotionOf(context);
    return AnimatedContainer(
      duration: reduceMotion
          ? Duration.zero
          : const Duration(milliseconds: 180),
      curve: Curves.easeOutCubic,
      width: width,
      height: height,
      child: _ThreadImageTile(
        url: widget.url,
        decodeHeight: maxHeight,
        enableViewer: widget.enableViewer,
        heroTag: widget.heroTag,
        onTap: widget.onTap,
        onAspectRatioResolved: _handleAspectRatioResolved,
      ),
    );
  }
}

class _CarouselThreadImage extends StatefulWidget {
  const _CarouselThreadImage({
    required this.url,
    required this.height,
    required this.minWidth,
    required this.maxWidth,
    required this.enableViewer,
    required this.heroTag,
    required this.onTap,
  });

  final String url;
  final double height;
  final double minWidth;
  final double maxWidth;
  final bool enableViewer;
  final Object heroTag;
  final VoidCallback onTap;

  @override
  State<_CarouselThreadImage> createState() => _CarouselThreadImageState();
}

class _CarouselThreadImageState extends State<_CarouselThreadImage> {
  static const double _defaultAspectRatio = 0.82;

  double? _aspectRatio;

  @override
  void initState() {
    super.initState();
    _aspectRatio = _ImageAspectRatioCache.get(widget.url);
  }

  @override
  void didUpdateWidget(covariant _CarouselThreadImage oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.url != widget.url) {
      _aspectRatio = _ImageAspectRatioCache.get(widget.url);
    }
  }

  void _handleAspectRatioResolved(double ratio) {
    if (!mounted) return;
    if (_aspectRatio != null && (_aspectRatio! - ratio).abs() < 0.01) return;
    setState(() => _aspectRatio = ratio);
  }

  @override
  Widget build(BuildContext context) {
    final ratio = _aspectRatio ?? _defaultAspectRatio;
    final width = (widget.height * ratio).clamp(
      widget.minWidth,
      widget.maxWidth,
    );
    final reduceMotion = McMotion.reduceMotionOf(context);

    return AnimatedContainer(
      duration: reduceMotion
          ? Duration.zero
          : const Duration(milliseconds: 180),
      curve: Curves.easeOutCubic,
      width: width,
      height: widget.height,
      child: _ThreadImageTile(
        url: widget.url,
        decodeHeight: widget.height,
        enableViewer: widget.enableViewer,
        heroTag: widget.heroTag,
        onTap: widget.onTap,
        onAspectRatioResolved: _handleAspectRatioResolved,
      ),
    );
  }
}

class _ThreadImageTile extends StatefulWidget {
  const _ThreadImageTile({
    required this.url,
    required this.decodeHeight,
    required this.enableViewer,
    required this.heroTag,
    required this.onTap,
    required this.onAspectRatioResolved,
  });

  final String url;
  final double decodeHeight;
  final bool enableViewer;
  final Object heroTag;
  final VoidCallback onTap;
  final ValueChanged<double> onAspectRatioResolved;

  @override
  State<_ThreadImageTile> createState() => _ThreadImageTileState();
}

class _ThreadImageTileState extends State<_ThreadImageTile> {
  ImageStream? _imageStream;
  ImageStreamListener? _imageStreamListener;
  String? _resolvedUrl;

  @override
  void didUpdateWidget(covariant _ThreadImageTile oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.url != widget.url) {
      _detachStream();
      _resolvedUrl = null;
    }
  }

  @override
  void dispose() {
    _detachStream();
    super.dispose();
  }

  void _detachStream() {
    final stream = _imageStream;
    final listener = _imageStreamListener;
    if (stream != null && listener != null) {
      stream.removeListener(listener);
    }
    _imageStream = null;
    _imageStreamListener = null;
  }

  void _inspectAspectRatio(ImageProvider imageProvider) {
    final url = widget.url;
    if (_resolvedUrl == url) return;

    final cached = _ImageAspectRatioCache.get(url);
    if (cached != null) {
      _resolvedUrl = url;
      return;
    }

    _resolvedUrl = url;
    _detachStream();

    final stream = imageProvider.resolve(ImageConfiguration.empty);
    late final ImageStreamListener listener;
    listener = ImageStreamListener(
      (imageInfo, synchronousCall) {
        final imageWidth = imageInfo.image.width;
        final imageHeight = imageInfo.image.height;
        _detachStream();
        if (imageWidth <= 0 || imageHeight <= 0) return;

        final ratio = imageWidth / imageHeight;
        _ImageAspectRatioCache.put(url, ratio);

        void notify() {
          if (mounted && widget.url == url) {
            widget.onAspectRatioResolved(ratio);
          }
        }

        if (synchronousCall) {
          WidgetsBinding.instance.addPostFrameCallback((_) => notify());
        } else {
          notify();
        }
      },
      onError: (_, _) => _detachStream(),
    );

    _imageStream = stream;
    _imageStreamListener = listener;
    stream.addListener(listener);
  }

  Widget _placeholder(BuildContext context) => ColoredBox(
    color: context.mc.secondary,
    child: const Center(child: CupertinoActivityIndicator(radius: 10)),
  );

  Widget _failure(BuildContext context) => ColoredBox(
    color: context.mc.secondary,
    child: Center(
      child: Icon(
        CupertinoIcons.photo,
        size: 24,
        color: context.mc.secondaryLabel,
      ),
    ),
  );

  Widget _picture(ImageProvider provider) {
    _inspectAspectRatio(provider);
    return Image(
      image: provider,
      fit: BoxFit.cover,
      width: double.infinity,
      height: double.infinity,
      gaplessPlayback: true,
      frameBuilder: (context, child, frame, synchronous) =>
          frame != null || synchronous ? child : _placeholder(context),
      errorBuilder: (context, _, _) => _failure(context),
    );
  }

  Widget _buildImage(BuildContext context, int memCacheHeight) {
    final provider = schoolImageProvider(widget.url);
    if (provider == null) return _failure(context);
    if (provider is! CachedNetworkImageProvider) {
      return _picture(
        ResizeImage.resizeIfNeeded(null, memCacheHeight, provider),
      );
    }
    return CachedNetworkImage(
      imageUrl: provider.url,
      fit: BoxFit.cover,
      width: double.infinity,
      height: double.infinity,
      cacheManager: AppImageCacheManager(),
      memCacheHeight: memCacheHeight,
      fadeInDuration: const Duration(milliseconds: 220),
      fadeOutDuration: const Duration(milliseconds: 220),
      useOldImageOnUrlChange: true,
      imageBuilder: (context, imageProvider) => _picture(imageProvider),
      placeholder: (context, _) => _placeholder(context),
      errorWidget: (context, _, _) => _failure(context),
    );
  }

  @override
  Widget build(BuildContext context) {
    final dpr = MediaQuery.devicePixelRatioOf(context);
    final memCacheHeight = (widget.decodeHeight * dpr).round();

    final tile = McSmoothCorners.clip(
      borderRadius: BorderRadius.circular(McRadii.md),
      side: BorderSide(
        color: context.mc.border.withValues(alpha: 0.6),
        width: 0.5,
      ),
      child: ColoredBox(
        color: context.mc.secondary,
        child: _buildImage(context, memCacheHeight),
      ),
    );

    if (!widget.enableViewer) return tile;

    return GestureDetector(
      onTap: widget.onTap,
      child: Hero(tag: widget.heroTag, child: tile),
    );
  }
}

class _ThreadCarouselScrollBehavior extends CupertinoScrollBehavior {
  const _ThreadCarouselScrollBehavior();

  @override
  Set<PointerDeviceKind> get dragDevices => const {
    PointerDeviceKind.touch,
    PointerDeviceKind.mouse,
    PointerDeviceKind.trackpad,
    PointerDeviceKind.stylus,
  };

  @override
  Widget buildScrollbar(
    BuildContext context,
    Widget child,
    ScrollableDetails details,
  ) {
    return child;
  }
}
