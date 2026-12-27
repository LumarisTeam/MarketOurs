import 'package:flutter_cache_manager/flutter_cache_manager.dart';

import '../school/school_scope.dart';

/// Disk cache for public network images, one per school.
///
/// Private attachments never pass through this cache; see `PrivateSchoolImage`.
/// Limits are sized conservatively — the LRU eviction makes sure we stay within
/// bounds even when images are large.
class AppImageCacheManager extends CacheManager with ImageCacheManager {
  /// 旧版所有图片共用的缓存。
  static const legacyKey = 'marketOursImageCache';

  static final Map<String, AppImageCacheManager> _instances = {};

  /// Returns the cache of the current school.
  factory AppImageCacheManager() => _of('images.${SchoolScope.instance.slug}');

  static AppImageCacheManager _of(String key) =>
      _instances.putIfAbsent(key, () => AppImageCacheManager._(key));

  /// 升级到多学校版本后清空旧版的共用缓存。
  static Future<void> clearLegacy() => _of(legacyKey).emptyCache();

  AppImageCacheManager._(String key)
      : super(
          Config(
            key,
            maxNrOfCacheObjects: 5000,
            stalePeriod: const Duration(days: 30),
            repo: JsonCacheInfoRepository(databaseName: key),
            fileService: HttpFileService(),
          ),
        );
}
