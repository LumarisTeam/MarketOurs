import 'package:dio/dio.dart';
import 'package:flutter/widgets.dart';
import 'package:shared_preferences/shared_preferences.dart';

/// 旧版客户端、旧链接与旧会话唯一对应的学校。
const legacySchoolSlug = 'xauat';

final _slugPattern = RegExp(r'^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])$');

bool isValidSchoolSlug(String value) => _slugPattern.hasMatch(value);

/// 应用当前所在的学校。同一时刻只有一所；切校、登出或换号时进入新的代次：
/// 在途请求被取消，迟到的响应被丢弃，界面与全部 Provider 从头建立。
class SchoolScope extends ChangeNotifier {
  SchoolScope._();

  static final SchoolScope instance = SchoolScope._();
  static const _slugKey = 'school.current';

  String _slug = legacySchoolSlug;
  int _generation = 0;
  int _revision = 0;
  CancelToken _cancelToken = CancelToken();
  String? _pendingLocation;

  String get slug => _slug;

  /// 请求代次；请求发出后若已变化，其结果不得使用。
  int get generation => _generation;

  /// 界面代次；变化时重建整棵界面树。
  int get revision => _revision;

  CancelToken get cancelToken => _cancelToken;

  Future<void> restore() async {
    final prefs = await SharedPreferences.getInstance();
    final saved = prefs.getString(_slugKey);
    _slug = saved != null && isValidSchoolSlug(saved)
        ? saved
        : legacySchoolSlug;
  }

  /// 使当前账号与学校的在途请求和内存中的图片失效。
  void invalidate() {
    _generation++;
    _cancelToken.cancel('scope changed');
    _cancelToken = CancelToken();
    PaintingBinding.instance.imageCache
      ..clear()
      ..clearLiveImages();
  }

  /// 登出或换号后重建界面。
  void restart({String? location}) {
    invalidate();
    _pendingLocation = location;
    _revision++;
    notifyListeners();
  }

  Future<void> switchTo(String slug, {String? location}) async {
    if (!isValidSchoolSlug(slug)) throw ArgumentError.value(slug, 'slug');
    invalidate();
    _slug = slug;
    final prefs = await SharedPreferences.getInstance();
    await prefs.setString(_slugKey, slug);
    restart(location: location);
  }

  /// 重建后首个页面的地址，只使用一次。
  String? takePendingLocation() {
    final location = _pendingLocation;
    _pendingLocation = null;
    return location;
  }

  @visibleForTesting
  void reset([String slug = legacySchoolSlug]) {
    _generation++;
    _cancelToken = CancelToken();
    _slug = slug;
    _pendingLocation = null;
  }
}
