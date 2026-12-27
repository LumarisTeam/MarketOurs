import 'school_scope.dart';

const publicWebBaseUrl = String.fromEnvironment(
  'PUBLIC_WEB_BASE_URL',
  defaultValue: 'https://lumalis.luckyfishes.site',
);

/// 分享、扫码、系统深链与推送共用的落地地址。学校始终来自链接本身；
/// 没有学校的旧链接只对应西建大，从不按内容 ID 猜测学校。
class SchoolLink {
  const SchoolLink(this.slug, this.location, {this.isSupported = true});

  final String slug;

  /// 应用内地址，不含学校。
  final String location;

  /// 当前版本能否打开该地址；不能时提示升级。
  final bool isSupported;

  static final _supported = [
    RegExp(r'^/$'),
    RegExp(r'^/post/(?!create$)[A-Za-z0-9_-]+$'),
    RegExp(r'^/user/[A-Za-z0-9_-]+$'),
    RegExp(r'^/teacher-comments(/course)?$'),
    RegExp(r'^/(notifications|profile|login)$'),
  ];

  /// 无法识别或不属于本应用时返回 null。
  static SchoolLink? parse(Uri uri) {
    var segments = uri.pathSegments.where((s) => s.isNotEmpty).toList();
    switch (uri.scheme) {
      case 'marketours':
        if (uri.host != 's') return null;
        segments = ['s', ...segments];
      case 'https' || 'http':
        if (uri.host != Uri.parse(publicWebBaseUrl).host) return null;
      case '':
        if (uri.host.isNotEmpty) return null;
      default:
        return null;
    }

    var slug = legacySchoolSlug;
    if (segments.firstOrNull == 's') {
      if (segments.length < 2 || !isValidSchoolSlug(segments[1])) return null;
      slug = segments[1];
      segments = segments.sublist(2);
    }
    final path = '/${segments.join('/')}';
    return SchoolLink(
      slug,
      uri.hasQuery ? '$path?${uri.query}' : path,
      isSupported: _supported.any((pattern) => pattern.hasMatch(path)),
    );
  }

  /// 推送数据。旧版推送没有学校，只来自西建大。
  static SchoolLink fromPush(Map<String, dynamic> data) {
    String? text(String key) {
      final value = data[key]?.toString().trim();
      return value == null || value.isEmpty ? null : value;
    }

    final deepLink = text('deepLink');
    if (deepLink != null) {
      final uri = Uri.tryParse(deepLink);
      final link = uri == null || uri.hasScheme ? null : parse(uri);
      if (link != null) return link;
    }
    final declared = text('schoolSlug');
    final slug = declared != null && isValidSchoolSlug(declared)
        ? declared
        : legacySchoolSlug;
    final target = text('targetId');
    final post = target == null ? null : parse(Uri(path: '/post/$target'));
    // 有 deepLink 或类型说明时不再猜测目标，直接进入通知列表。
    return declared == null && deepLink == null && (post?.isSupported ?? false)
        ? post!
        : SchoolLink(slug, '/notifications');
  }

  static String shareUrl(String slug, String location) =>
      Uri.parse(publicWebBaseUrl).resolve('/s/$slug$location').toString();

  /// 打开此链接的应用内入口；他校链接须先确认切换。
  String get landing => slug == SchoolScope.instance.slug && isSupported
      ? location
      : Uri(
          path: openSchoolPath,
          queryParameters: {
            'slug': slug,
            'to': location,
            if (!isSupported) 'unsupported': '1',
          },
        ).toString();
}

const openSchoolPath = '/open-school';
