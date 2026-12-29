import 'dart:convert';
import 'dart:io';

import 'package:flutter/painting.dart';
import 'package:flutter/widgets.dart' show Key;
import 'package:image_picker/image_picker.dart';

import '../school/school_image.dart';

/// Represents a single image in an editable list, which may be either
/// an already-uploaded remote URL or a locally picked file.
class EditableImageEntry {
  const EditableImageEntry({
    required this.id,
    required this.displayUrl,
    this.isExisting = false,
    this.remoteUrl,
    this.localFile,
  });

  /// Stable unique key used to identify the entry.
  final Key id;

  /// URL or file path used to display the thumbnail.
  final String displayUrl;

  /// Whether this image already exists on the server.
  final bool isExisting;

  /// The remote URL (only valid when [isExisting] is true).
  final String? remoteUrl;

  /// The local file (only valid when [isExisting] is false).
  final XFile? localFile;
}

final _transparentPixel = base64Decode(
  'R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7',
);

/// Image provider for an [EditableImageEntry]. Returns a transparent pixel
/// when the remote URL is not readable from the current school.
ImageProvider editableImageProvider(EditableImageEntry entry) {
  if (entry.isExisting) {
    return schoolImageProvider(entry.remoteUrl ?? entry.displayUrl) ??
        MemoryImage(_transparentPixel);
  }
  final localFile = entry.localFile;
  if (localFile == null) return MemoryImage(_transparentPixel);
  return FileImage(File(localFile.path));
}

/// Image provider for a remote image URL. Returns a transparent pixel when the
/// URL is not readable from the current school.
ImageProvider urlImageProvider(String url) =>
    schoolImageProvider(url) ?? MemoryImage(_transparentPixel);

/// Image provider for a locally picked file.
ImageProvider localImageProvider(XFile file) => FileImage(File(file.path));
