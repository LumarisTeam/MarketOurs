import 'dart:async';
import 'dart:ui';

import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_localizations/flutter_localizations.dart'
    as flutter_l10n;
import 'package:feedback_sdk/feedback_sdk.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_riverpod/misc.dart' show Override;
import 'package:luamris_ui/luamris_ui.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart' show GlobalMaterialLocalizations;
import 'package:shared_preferences/shared_preferences.dart';

import 'l10n/app_localizations.dart';
import 'providers/glass_style_provider.dart';
import 'providers/locale_provider.dart';
import 'providers/theme_provider.dart';
import 'router/app_router.dart';
import 'school/school_scope.dart';
import 'services/api_service.dart';
import 'services/app_logger.dart';
import 'services/image_cache_manager.dart';
import 'services/push_notification_service.dart';
import 'ui/app_responsive.dart';
import 'ui/macos_window.dart';

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  ApiService.setLocale(PlatformDispatcher.instance.locale.languageCode);

  await SchoolScope.instance.restore();
  await FeedbackSdk.init(feedbackConfigFor(SchoolScope.instance.slug));
  unawaited(_clearLegacyImages());

  runApp(const SchoolRoot(child: MarketOursApp()));
}

/// 反馈始终标注当前学校；切校时重新初始化。
FeedbackConfig feedbackConfigFor(String slug) => FeedbackConfig(
  baseUrl: 'https://feedbackapi.luckyfishes.site', // TODO: 后端上 TLS 后换 https
  appName: 'lumalis',
  sn: 'lumalis-prod',
  centerId: 'fc_06gyx8a9xqkmxy68edxjxzrfem',
  school: slug,
);

/// 旧版图片缓存不分学校，升级后清空一次。
Future<void> _clearLegacyImages() async {
  const key = 'school.legacy_images_cleared';
  final prefs = await SharedPreferences.getInstance();
  if (prefs.getBool(key) ?? false) return;
  try {
    await AppImageCacheManager.clearLegacy();
    await prefs.setBool(key, true);
  } catch (error) {
    AppLogger.warn('School', 'Legacy image cache was not cleared');
  }
}

/// 学校或账号变化时丢弃全部 Provider、路由与页面状态，从头建立。
class SchoolRoot extends StatefulWidget {
  const SchoolRoot({super.key, required this.child, this.overrides = const []});

  final Widget child;
  final List<Override> overrides;

  @override
  State<SchoolRoot> createState() => _SchoolRootState();
}

class _SchoolRootState extends State<SchoolRoot> {
  final _scope = SchoolScope.instance;
  late String _slug = _scope.slug;

  @override
  void initState() {
    super.initState();
    _scope.addListener(_onScopeChanged);
  }

  @override
  void dispose() {
    _scope.removeListener(_onScopeChanged);
    super.dispose();
  }

  void _onScopeChanged() {
    if (_slug != _scope.slug) {
      _slug = _scope.slug;
      unawaited(FeedbackSdk.init(feedbackConfigFor(_slug)));
    }
    setState(() {});
  }

  @override
  Widget build(BuildContext context) => ProviderScope(
    key: ValueKey(_scope.revision),
    overrides: widget.overrides,
    child: widget.child,
  );
}

class MarketOursApp extends ConsumerWidget {
  const MarketOursApp({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final router = ref.watch(appRouterProvider);
    final themeMode = ref.watch(themeModeNotifierProvider);
    final appLocale = ref.watch(localeNotifierProvider);
    final glassStyle = ref.watch(glassStyleNotifierProvider);

    ref.listen(appRouterProvider, (_, next) {
      PushNotificationService.instance.initialize(router: next);
    });
    PushNotificationService.instance.initialize(router: router);

    final brightness =
        themeMode.forcedBrightness ?? MediaQuery.platformBrightnessOf(context);
    final colors = brightness == Brightness.dark
        ? McColors.dark
        : McColors.light;

    return CupertinoApp.router(
      // `build` runs above the app's Localizations widget, so looking up
      // AppLocalizations with this context would always return null during
      // the initial build. Resolve the localized title inside CupertinoApp's
      // localization scope instead.
      onGenerateTitle: (context) => AppLocalizations.of(context).appTitle,
      debugShowCheckedModeBanner: false,
      routerConfig: router,
      locale: appLocale,
      supportedLocales: supportedLocales,
      localizationsDelegates: [
        AppLocalizations.delegate,
        // Must include both material_ui/cupertino_ui delegates and Flutter's
        // built-in delegates: luamris_ui (e.g. McCodeField paste menu) imports
        // package:flutter/cupertino.dart and looks up Flutter's
        // CupertinoLocalizations, while app pages import cupertino_ui/material_ui.
        GlobalMaterialLocalizations.delegate,
        flutter_l10n.GlobalMaterialLocalizations.delegate,
        flutter_l10n.GlobalWidgetsLocalizations.delegate,
        GlobalCupertinoLocalizations.delegate,
        flutter_l10n.GlobalCupertinoLocalizations.delegate,
      ],
      builder: (context, child) {
        return McGlassTheme(
          style: glassStyle,
          child: McThemeData.wrap(
            colors: colors,
            locale: appLocale,
            child: MediaQuery(
              data: MediaQuery.of(context)
                  .copyWith(platformBrightness: brightness),
              child: MacosWindow.isMacOS
                  ? _MacosWindowLayout(router: router, child: child!)
                  : child!,
            ),
          ),
        );
      },
      theme: CupertinoThemeData(
        brightness: brightness,
        primaryColor: colors.primary,
        scaffoldBackgroundColor: colors.background,
        barBackgroundColor: colors.background,
        textTheme: CupertinoTextThemeData(
          primaryColor: colors.primary,
          textStyle: TextStyle(
            color: colors.foreground,
            fontSize: 16,
            height: 1.5,
          ),
        ),
      ),
    );
  }
}

class _MacosWindowLayout extends StatefulWidget {
  const _MacosWindowLayout({required this.router, required this.child});

  final GoRouter router;
  final Widget child;

  @override
  State<_MacosWindowLayout> createState() => _MacosWindowLayoutState();
}

class _MacosWindowLayoutState extends State<_MacosWindowLayout> {
  @override
  void initState() {
    super.initState();
    widget.router.routerDelegate.addListener(_onRouteChanged);
  }

  @override
  void didUpdateWidget(covariant _MacosWindowLayout oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.router != widget.router) {
      oldWidget.router.routerDelegate.removeListener(_onRouteChanged);
      widget.router.routerDelegate.addListener(_onRouteChanged);
    }
  }

  void _onRouteChanged() {
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (mounted) setState(() {});
    });
  }

  @override
  void dispose() {
    widget.router.routerDelegate.removeListener(_onRouteChanged);
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final path = widget
        .router
        .routerDelegate
        .currentConfiguration
        .lastOrNull
        ?.matchedLocation;
    final isMainRoute = {
      AppRoutePaths.home,
      AppRoutePaths.teacherComments,
      AppRoutePaths.notifications,
      AppRoutePaths.profile,
    }.contains(path);
    if (isMainRoute && AppResponsive.isDesktop(context)) return widget.child;

    return Column(
      children: [
        GestureDetector(
          key: const ValueKey('macos-titlebar-reservation'),
          behavior: HitTestBehavior.opaque,
          onPanStart: (_) => MacosWindow.startDragging(),
          onDoubleTap: MacosWindow.zoom,
          child: ColoredBox(
            color: context.mc.groupedBackground,
            child: const SizedBox(height: 28, width: double.infinity),
          ),
        ),
        Expanded(child: widget.child),
      ],
    );
  }
}
