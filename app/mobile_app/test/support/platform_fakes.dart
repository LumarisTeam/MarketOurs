import 'dart:io';

import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';

/// 图片缓存需要的目录；返回独立临时目录，测试结束后删除。
void fakePathProvider() {
  final directory = Directory.systemTemp.createTempSync('mo-flutter-test');
  TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
      .setMockMethodCallHandler(
        const MethodChannel('plugins.flutter.io/path_provider'),
        (_) async => directory.path,
      );
  addTearDown(() {
    if (directory.existsSync()) directory.deleteSync(recursive: true);
  });
}
