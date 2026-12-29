import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:luamris_ui/luamris_ui.dart';

/// Compatibility aliases for the responsive helpers now provided by
/// `luamris_ui`. New code should use [McResponsive] and friends directly.
@Deprecated('Use McBreakpoints from luamris_ui instead.')
abstract final class AppBreakpoints {
  static const tablet = McBreakpoints.tablet;
  static const desktop = McBreakpoints.desktop;
}

@Deprecated('Use McResponsive from luamris_ui instead.')
abstract final class AppResponsive {
  static bool isPhone(BuildContext context) => McResponsive.isPhone(context);
  static bool isTablet(BuildContext context) => McResponsive.isTablet(context);
  static bool isDesktop(BuildContext context) =>
      McResponsive.isDesktop(context);
  static bool isWideTwoPane(BuildContext context) =>
      McResponsive.isWideTwoPane(context);
  static double contentMaxWidth(BuildContext context, {double? fallback}) =>
      McResponsive.contentMaxWidth(context, fallback: fallback);
  static double formMaxWidth(BuildContext context) =>
      McResponsive.formMaxWidth(context);
  static double readableMaxWidth(BuildContext context, {double? fallback}) =>
      McResponsive.readableMaxWidth(context, fallback: fallback);
  static double sheetMaxWidth(BuildContext context) =>
      McResponsive.sheetMaxWidth(context);
  static double sidePaneWidth(BuildContext context) =>
      McResponsive.sidePaneWidth(context);
  static double twoPaneGap(BuildContext context) =>
      McResponsive.twoPaneGap(context);
  static int listColumnCount(BuildContext context) =>
      McResponsive.listColumnCount(context);
  static double horizontalPadding(
    BuildContext context, {
    double narrow = 16,
    double tablet = 24,
    double desktop = 28,
  }) => McResponsive.horizontalPadding(
    context,
    narrow: narrow,
    tablet: tablet,
    desktop: desktop,
  );
  static EdgeInsets pagePadding(
    BuildContext context, {
    double narrow = 16,
    double wide = 24,
  }) => McResponsive.pagePadding(context, narrow: narrow, wide: wide);
  static EdgeInsets sliverPagePadding(
    BuildContext context, {
    double top = 12,
    double bottom = 24,
    double narrow = 16,
    double wide = 24,
  }) => McResponsive.sliverPagePadding(
    context,
    top: top,
    bottom: bottom,
    narrow: narrow,
    wide: wide,
  );
}

@Deprecated('Use McResponsiveCenter from luamris_ui instead.')
typedef AppResponsiveCenter = McResponsiveCenter;

@Deprecated('Use McResponsiveSliverPadding from luamris_ui instead.')
typedef AppResponsiveSliverPadding = McResponsiveSliverPadding;

@Deprecated('Use McTwoPane from luamris_ui instead.')
typedef AppTwoPane = McTwoPane;
