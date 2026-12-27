import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../school/school_image.dart';
import 'cover_image.dart';

/// A drop-in replacement for `Image.network` that adds disk caching,
/// configurable memory-cache dimensions, and consistent Cupertino-style
/// loading / error placeholders.
///
/// ### Automatic decode-size calculation
///
/// When [width] (or [height]) is a finite number the widget computes a
/// matching decode size as `(displaySize × devicePixelRatio).round()`.  With
/// both given, the image keeps its proportions and covers that box — a
/// 88×88 logical-pixel thumbnail on a 3× display is decoded with a short side
/// of ≈264 px instead of the full uploaded resolution (often 1920 px).
///
/// Pass explicit [cacheWidth]/[cacheHeight] to override, or leave both
/// `null` to decode at full resolution (useful for full-screen viewers where
/// fidelity matters more than memory).
class AppNetworkImage extends StatelessWidget {
  const AppNetworkImage({
    super.key,
    required this.url,
    this.width,
    this.height,
    this.fit = BoxFit.cover,
    this.borderRadius,
    this.gaplessPlayback = false,
    this.loadingPlaceholder,
    this.errorPlaceholder,
    this.cacheWidth,
    this.cacheHeight,
  });

  /// Remote image URL.
  final String url;

  /// Display width in logical pixels.  Used to compute the decode width unless
  /// overridden by [cacheWidth].
  final double? width;

  /// Display height in logical pixels.  Used to compute the decode height
  /// unless overridden by [cacheHeight].
  final double? height;

  /// How the image should be inscribed into the box.
  final BoxFit? fit;

  /// Optional clip radius applied via an outer [ClipRRect].
  final double? borderRadius;

  /// Whether to show the previously-loaded image while the new one loads.
  final bool gaplessPlayback;

  /// Placeholder shown while the image is loading.
  ///
  /// Default: a [CupertinoActivityIndicator] centered on
  /// [McColors.secondary] background.
  final Widget? loadingPlaceholder;

  /// Widget shown when the image fails to load.
  ///
  /// Default: a [CupertinoIcons.photo] icon on [McColors.secondary]
  /// background.
  final Widget? errorPlaceholder;

  /// Explicit decode width (pixels).  Overrides the automatic
  /// calculation derived from [width].
  final int? cacheWidth;

  /// Explicit decode height (pixels).  Overrides the automatic
  /// calculation derived from [height].
  final int? cacheHeight;

  // ---- helpers -----------------------------------------------------------

  static int? _resolveCacheDim(
    double? displaySize,
    int? override,
    BuildContext context,
  ) {
    if (override != null) return override;
    if (displaySize == null || displaySize == double.infinity) return null;
    final dpr = MediaQuery.devicePixelRatioOf(context);
    return (displaySize * dpr).round();
  }

  // ---- build -------------------------------------------------------------

  @override
  Widget build(BuildContext context) {
    final resolvedCacheWidth = _resolveCacheDim(width, cacheWidth, context);
    final resolvedCacheHeight = _resolveCacheDim(height, cacheHeight, context);

    final provider = schoolImageProvider(url);
    final Widget image;
    if (provider == null) {
      image = SizedBox(
        width: width,
        height: height,
        child: errorPlaceholder ?? _defaultErrorPlaceholder(context),
      );
    } else {
      image = Image(
        // With both sides given, ResizeImage would stretch the image to them.
        image: resolvedCacheWidth != null && resolvedCacheHeight != null
            ? CoverImage(
                provider,
                width: resolvedCacheWidth,
                height: resolvedCacheHeight,
              )
            : ResizeImage.resizeIfNeeded(
                resolvedCacheWidth,
                resolvedCacheHeight,
                provider,
              ),
        width: width,
        height: height,
        fit: fit,
        gaplessPlayback: gaplessPlayback,
        frameBuilder: (context, child, frame, synchronous) => synchronous
            ? child
            : AnimatedSwitcher(
                duration: const Duration(milliseconds: 300),
                child: frame != null
                    ? child
                    : SizedBox(
                        width: width,
                        height: height,
                        child:
                            loadingPlaceholder ??
                            _defaultLoadingPlaceholder(context),
                      ),
              ),
        errorBuilder: (context, _, _) => SizedBox(
          width: width,
          height: height,
          child: errorPlaceholder ?? _defaultErrorPlaceholder(context),
        ),
      );
    }

    if (borderRadius != null) {
      return ClipRRect(
        borderRadius: BorderRadius.circular(borderRadius!),
        child: image,
      );
    }

    return image;
  }

  static Widget _defaultLoadingPlaceholder(BuildContext context) {
    return Container(
      color: context.mc.secondary,
      child: const Center(child: CupertinoActivityIndicator(radius: 10)),
    );
  }

  static Widget _defaultErrorPlaceholder(BuildContext context) {
    return Container(
      color: context.mc.secondary,
      child: Center(
        child: Icon(
          CupertinoIcons.photo,
          size: 24,
          color: context.mc.secondaryLabel,
        ),
      ),
    );
  }
}
