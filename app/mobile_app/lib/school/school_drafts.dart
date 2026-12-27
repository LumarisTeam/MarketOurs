import 'dart:async';

import 'package:flutter/widgets.dart';
import 'package:shared_preferences/shared_preferences.dart';

import 'school_scope.dart';

/// 文字草稿按学校、成员与用途分开保存；登出时删除本人在本校的草稿。
class SchoolDrafts {
  SchoolDrafts(this.memberId) : slug = SchoolScope.instance.slug;

  final String slug;
  final String memberId;

  String get _prefix => 'draft.$slug.$memberId.';

  Future<String> read(String name) async =>
      (await SharedPreferences.getInstance()).getString('$_prefix$name') ?? '';

  Future<void> write(String name, String text) async {
    // 切校或换号后，旧页面不得再写入。
    if (SchoolScope.instance.slug != slug) return;
    final prefs = await SharedPreferences.getInstance();
    if (text.isEmpty) {
      await prefs.remove('$_prefix$name');
    } else {
      await prefs.setString('$_prefix$name', text);
    }
  }

  /// 恢复草稿并在输入时保存；已有内容时不覆盖。
  Future<void> attach(String name, TextEditingController controller) async {
    final saved = await read(name);
    if (controller.text.isEmpty && saved.isNotEmpty) controller.text = saved;
    var last = controller.text;
    controller.addListener(() {
      if (controller.text == last) return;
      last = controller.text;
      unawaited(write(name, last));
    });
  }

  Future<void> clear() async {
    final prefs = await SharedPreferences.getInstance();
    for (final key in prefs.getKeys().where((k) => k.startsWith(_prefix))) {
      await prefs.remove(key);
    }
  }
}
