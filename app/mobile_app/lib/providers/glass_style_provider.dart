import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:shared_preferences/shared_preferences.dart';

import '../services/app_logger.dart';

final glassStyleNotifierProvider =
    NotifierProvider<GlassStyleNotifier, McGlassStyle>(GlassStyleNotifier.new);

class GlassStyleNotifier extends Notifier<McGlassStyle> {
  static const _prefsKey = 'app.liquid_glass_enabled';

  @override
  McGlassStyle build() {
    Future.microtask(() async {
      try {
        final prefs = await SharedPreferences.getInstance();
        final enabled = prefs.getBool(_prefsKey);
        if (enabled != null) {
          final style = enabled ? McGlassStyle.liquid : McGlassStyle.frosted;
          if (style != state) {
            state = style;
          }
        }
      } catch (e) {
        AppLogger.warn(
          'GlassStyleNotifier',
          'Failed to load glass style preference',
          context: {'error': e.toString()},
        );
      }
    });

    return McGlassStyle.liquid;
  }

  Future<void> setLiquidEnabled(bool enabled) async {
    state = enabled ? McGlassStyle.liquid : McGlassStyle.frosted;
    try {
      final prefs = await SharedPreferences.getInstance();
      await prefs.setBool(_prefsKey, enabled);
    } catch (e) {
      AppLogger.warn(
        'GlassStyleNotifier',
        'Failed to persist glass style preference',
        context: {'error': e.toString()},
      );
    }
  }
}
