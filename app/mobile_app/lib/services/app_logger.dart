import 'dart:convert';

import 'package:flutter/foundation.dart';

class AppLogger {
  static const _redacted = '<redacted>';

  /// Field names (lowercase, without `_` and `-`) whose values are credentials.
  static const _credentialFields = {
    'code',
    'codeverifier',
    'bindcode',
    'authcode',
    'otp',
    'proof',
    'authorization',
    'cookie',
    'setcookie',
    'pushtoken',
  };

  /// Matches passwords, tokens and secrets under any prefix, for example
  /// `newPassword`, `refresh_token`, `X-Refresh-Token` or `clientSecret`.
  static final _credentialPattern = RegExp(r'(password|passwd|token|secret)$');

  static bool _isCredential(String field) {
    final name = field.toLowerCase().replaceAll(RegExp('[_-]'), '');
    return _credentialFields.contains(name) || _credentialPattern.hasMatch(name);
  }

  /// Returns a copy of [value] with credential fields replaced, at any depth.
  /// JSON objects or arrays passed as text are redacted the same way.
  static Object? redact(Object? value) {
    if (value is Map) {
      return {
        for (final entry in value.entries)
          entry.key.toString():
              entry.value != null && _isCredential(entry.key.toString())
              ? _redacted
              : redact(entry.value),
      };
    }
    if (value is Iterable) return value.map(redact).toList();
    if (value is String) {
      final text = value.trimLeft();
      if (text.startsWith('{') || text.startsWith('[')) {
        try {
          return redact(jsonDecode(text));
        } on FormatException {
          return value;
        }
      }
    }
    return value;
  }

  /// Returns [uri] as text with credential query parameters replaced.
  static String redactUri(Uri uri) {
    if (!uri.hasQuery) return uri.toString();
    return uri
        .replace(
          queryParameters: {
            for (final entry in uri.queryParametersAll.entries)
              entry.key: _isCredential(entry.key) ? [_redacted] : entry.value,
          },
        )
        .toString();
  }

  static void info(
    String tag,
    String message, {
    Map<String, Object?>? context,
  }) {
    _log('INFO', tag, message, context: context);
  }

  static void warn(
    String tag,
    String message, {
    Map<String, Object?>? context,
  }) {
    _log('WARN', tag, message, context: context);
  }

  static void error(
    String tag,
    String message, {
    Map<String, Object?>? context,
    Object? error,
    StackTrace? stackTrace,
  }) {
    _log(
      'ERROR',
      tag,
      message,
      context: context,
      error: error,
      stackTrace: stackTrace,
    );
  }

  static void _log(
    String level,
    String tag,
    String message, {
    Map<String, Object?>? context,
    Object? error,
    StackTrace? stackTrace,
  }) {
    final buffer = StringBuffer(
      '[${DateTime.now().toIso8601String()}][$level][$tag] $message',
    );

    if (context != null && context.isNotEmpty) {
      buffer.write(' | ${_stringify(redact(context))}');
    }

    if (error != null) {
      buffer.write(' | error=$error');
    }

    if (stackTrace != null) {
      buffer.write('\n$stackTrace');
    }

    debugPrint(buffer.toString());
  }

  static String stringifyValue(Object? value) => _stringify(redact(value));

  static String _stringify(Object? value) {
    if (value == null) {
      return 'null';
    }

    if (value is String) {
      return value;
    }

    try {
      return const JsonEncoder.withIndent('  ').convert(value);
    } catch (_) {
      return value.toString();
    }
  }
}
