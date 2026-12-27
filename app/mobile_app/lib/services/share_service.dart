import 'package:flutter/widgets.dart';
import 'package:share_plus/share_plus.dart';

import '../models/post.dart';
import '../school/school_link.dart';
import '../school/school_scope.dart';

class ShareService {
  const ShareService();

  String buildPostShareUrl(String postId) =>
      SchoolLink.shareUrl(SchoolScope.instance.slug, '/post/$postId');

  Future<void> sharePost(PostDto post, {Rect? sharePositionOrigin}) {
    return SharePlus.instance.share(
      ShareParams(
        uri: Uri.parse(buildPostShareUrl(post.id)),
        sharePositionOrigin: sharePositionOrigin,
      ),
    );
  }
}
