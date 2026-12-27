import 'dart:math' as math;
import 'dart:ui' as ui;

import 'package:flutter/painting.dart';

/// Decodes an image to the smallest size that still fills a [width] x [height]
/// box (in physical pixels) with [BoxFit.cover], keeping its proportions.
/// Neither [ResizeImagePolicy] does that: `exact` distorts the image and `fit`
/// limits its long side.
class CoverImage extends ResizeImage {
  /// Policy and upscaling only make up the cache key here. This combination
  /// keeps the entry apart from a plain [ResizeImage] of the same image.
  const CoverImage(
    super.imageProvider, {
    required int super.width,
    required int super.height,
  }) : super(policy: ResizeImagePolicy.fit, allowUpscaling: true);

  /// [size] is in logical pixels.
  factory CoverImage.square(
    ImageProvider provider,
    double size,
    double devicePixelRatio,
  ) {
    final side = (size * devicePixelRatio).ceil();
    return CoverImage(provider, width: side, height: side);
  }

  @override
  ImageStreamCompleter loadImage(
    ResizeImageKey key,
    ImageDecoderCallback decode,
  ) => super.loadImage(
    key,
    (buffer, {getTargetSize}) => decode(buffer, getTargetSize: targetSize),
  );

  ui.TargetImageSize targetSize(int intrinsicWidth, int intrinsicHeight) {
    final scale = math.max(width! / intrinsicWidth, height! / intrinsicHeight);
    if (scale >= 1) return const ui.TargetImageSize();
    return ui.TargetImageSize(
      width: (intrinsicWidth * scale).ceil(),
      height: (intrinsicHeight * scale).ceil(),
    );
  }
}
