import 'dart:convert';

import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:shared_preferences/shared_preferences.dart';

import '../models/auth.dart';
import '../models/auth_session.dart';
import '../models/user.dart';
import '../school/school_scope.dart';
import 'app_logger.dart';

abstract class AuthStorage {
  Future<AuthSession?> readSession();

  Future<String?> readAccessToken();

  Future<String?> readRefreshToken();

  Future<void> saveTokens(TokenDto token);

  Future<void> saveUser(UserDto user);

  Future<void> clear();
}

/// 旧版客户端留下的会话，首次刷新须经旧入口换发。
abstract class LegacySessionStorage {
  Future<bool> isLegacySession();
}

/// 会话按学校分别保存；创建时即固定所属学校，不会读到其他学校的令牌。
class SecureAuthStorage implements AuthStorage, LegacySessionStorage {
  SecureAuthStorage({FlutterSecureStorage? secureStorage, String? slug})
    : slug = slug ?? SchoolScope.instance.slug,
      _secureStorage = secureStorage ?? const FlutterSecureStorage(),
      _secureStorageEnabled = !_shouldBypassSecureStorageForCurrentPlatform();

  static const _legacyAccessTokenKey = 'auth.access_token';
  static const _legacyRefreshTokenKey = 'auth.refresh_token';
  static const _legacyUserKey = 'auth.user';

  final String slug;

  String get _accessTokenKey => 'school.$slug.access_token';
  String get _refreshTokenKey => 'school.$slug.refresh_token';
  String get _userKey => 'school.$slug.user';
  String get _legacyMarkerKey => 'school.$slug.legacy_session';

  Future<void>? _migration;

  /// 旧版只有西建大会话；移入西建大分区后删除旧键。
  Future<void> _migrate() => _migration ??= () async {
    if (slug != legacySchoolSlug) return;
    final prefs = await SharedPreferences.getInstance();
    final refresh = await _readValue(
      secureKey: _legacyRefreshTokenKey,
      prefs: prefs,
    );
    if (refresh != null && refresh.isNotEmpty) {
      final current = await _readValue(
        secureKey: _refreshTokenKey,
        prefs: prefs,
      );
      if (current == null || current.isEmpty) {
        await _writeValue(
          secureKey: _accessTokenKey,
          value: await _readValue(
            secureKey: _legacyAccessTokenKey,
            prefs: prefs,
          ),
          prefs: prefs,
        );
        await _writeValue(
          secureKey: _refreshTokenKey,
          value: refresh,
          prefs: prefs,
        );
        final user = prefs.getString(_legacyUserKey);
        if (user != null) await prefs.setString(_userKey, user);
        await prefs.setBool(_legacyMarkerKey, true);
      }
      await _deleteValue(secureKey: _legacyAccessTokenKey, prefs: prefs);
      await _deleteValue(secureKey: _legacyRefreshTokenKey, prefs: prefs);
    }
    await prefs.remove(_legacyUserKey);
  }();

  @override
  Future<bool> isLegacySession() async {
    await _migrate();
    final prefs = await SharedPreferences.getInstance();
    return prefs.getBool(_legacyMarkerKey) ?? false;
  }

  final FlutterSecureStorage _secureStorage;
  bool _secureStorageEnabled;
  bool _loggedSecureStorageDisabled = false;

  @override
  Future<AuthSession?> readSession() async {
    await _migrate();
    final prefs = await SharedPreferences.getInstance();
    final accessToken = await _readValue(
      secureKey: _accessTokenKey,
      prefs: prefs,
    );
    final refreshToken = await _readValue(
      secureKey: _refreshTokenKey,
      prefs: prefs,
    );
    final userJson = prefs.getString(_userKey);

    if ((accessToken?.isEmpty ?? true) &&
        (refreshToken?.isEmpty ?? true) &&
        (userJson == null || userJson.isEmpty)) {
      return null;
    }

    UserDto? user;
    if (userJson != null && userJson.isNotEmpty) {
      try {
        user = UserDto.fromJson(jsonDecode(userJson) as Map<String, dynamic>);
      } catch (_) {
        final mutablePrefs = await SharedPreferences.getInstance();
        await mutablePrefs.remove(_userKey);
      }
    }

    return AuthSession(
      accessToken: accessToken,
      refreshToken: refreshToken,
      user: user,
    );
  }

  @override
  Future<String?> readAccessToken() async {
    await _migrate();
    final prefs = await SharedPreferences.getInstance();
    return _readValue(secureKey: _accessTokenKey, prefs: prefs);
  }

  @override
  Future<String?> readRefreshToken() async {
    await _migrate();
    final prefs = await SharedPreferences.getInstance();
    return _readValue(secureKey: _refreshTokenKey, prefs: prefs);
  }

  @override
  Future<void> saveTokens(TokenDto token) async {
    final prefs = await SharedPreferences.getInstance();
    final writes = <Future<void>>[prefs.remove(_legacyMarkerKey)];

    if (token.accessToken != null) {
      writes.add(
        _writeValue(
          secureKey: _accessTokenKey,
          value: token.accessToken,
          prefs: prefs,
        ),
      );
    }

    if (token.refreshToken != null) {
      writes.add(
        _writeValue(
          secureKey: _refreshTokenKey,
          value: token.refreshToken,
          prefs: prefs,
        ),
      );
    }

    await Future.wait(writes);
  }

  @override
  Future<void> saveUser(UserDto user) async {
    final prefs = await SharedPreferences.getInstance();
    await prefs.setString(_userKey, jsonEncode(user.toJson()));
  }

  @override
  Future<void> clear() async {
    final prefs = await SharedPreferences.getInstance();
    await Future.wait([
      _deleteValue(secureKey: _accessTokenKey, prefs: prefs),
      _deleteValue(secureKey: _refreshTokenKey, prefs: prefs),
      prefs.remove(_userKey),
      prefs.remove(_legacyMarkerKey),
    ]);
  }

  Future<String?> _readValue({
    required String secureKey,
    required SharedPreferences prefs,
  }) async {
    if (!_secureStorageEnabled) {
      return prefs.getString(secureKey);
    }

    try {
      return await _secureStorage.read(key: secureKey);
    } catch (error) {
      _handleSecureStorageError('read', secureKey, error);
      return prefs.getString(secureKey);
    }
  }

  Future<void> _writeValue({
    required String secureKey,
    required String? value,
    required SharedPreferences prefs,
  }) async {
    if (value == null) {
      return;
    }

    if (!_secureStorageEnabled) {
      await prefs.setString(secureKey, value);
      return;
    }

    try {
      await _secureStorage.write(key: secureKey, value: value);
      await prefs.remove(secureKey);
    } catch (error) {
      _handleSecureStorageError('write', secureKey, error);
      await prefs.setString(secureKey, value);
    }
  }

  Future<void> _deleteValue({
    required String secureKey,
    required SharedPreferences prefs,
  }) async {
    if (!_secureStorageEnabled) {
      await prefs.remove(secureKey);
      return;
    }

    try {
      await _secureStorage.delete(key: secureKey);
    } catch (error) {
      _handleSecureStorageError('delete', secureKey, error);
    } finally {
      await prefs.remove(secureKey);
    }
  }

  void _handleSecureStorageError(
    String action,
    String key,
    Object error,
  ) {
    if (_shouldDisableSecureStorage(error)) {
      _secureStorageEnabled = false;
      if (_loggedSecureStorageDisabled) {
        return;
      }

      _loggedSecureStorageDisabled = true;
      AppLogger.warn(
        'AuthStorage',
        'Secure storage unavailable, falling back to SharedPreferences',
        context: {
          'action': action,
          'key': key,
          'error': error.toString(),
        },
      );
      return;
    }

    _logFallback(action, key, error);
  }

  bool _shouldDisableSecureStorage(Object error) {
    final errorStr = error.toString().toLowerCase();
    if (error is PlatformException) {
      final code = error.code.toLowerCase();
      final message = (error.message ?? '').toLowerCase();
      return code.contains('-34018') ||
          message.contains('required entitlement') ||
          message.contains("isn't present");
    }
    return errorStr.contains('operation') || errorStr.contains('not supported');
  }

  static bool _shouldBypassSecureStorageForCurrentPlatform() {
    return !kReleaseMode && defaultTargetPlatform == TargetPlatform.macOS;
  }

  void _logFallback(String action, String key, Object error) {
    AppLogger.warn(
      'AuthStorage',
      'Secure storage operation failed, using SharedPreferences fallback',
      context: {
        'action': action,
        'key': key,
        'error': error.toString(),
      },
    );
  }
}
