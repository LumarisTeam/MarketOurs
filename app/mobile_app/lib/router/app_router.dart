import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:go_router/go_router.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../pages/auth/auth_loading_screen.dart';
import '../pages/auth/forgot_password_screen.dart';
import '../pages/auth/login_screen.dart';
import '../pages/auth/login_verify_screen.dart';
import '../pages/auth/oauth_webview_screen.dart';
import '../pages/auth/register_screen.dart';
import '../pages/auth/register_verify_screen.dart';
import '../pages/auth/reset_password_screen.dart';
import '../pages/home/home_screen.dart';
import '../pages/feedback/feedback_screen.dart';
import '../pages/post/create_post_screen.dart';
import '../pages/post/post_detail_screen.dart';
import '../pages/teacher/teacher_comments_screen.dart';
import '../pages/profile/binding_screen.dart';
import '../pages/profile/following_screen.dart';
import '../pages/profile/profile_screen.dart';
import '../pages/profile/public_profile_screen.dart';
import '../pages/notification/notification_screen.dart';
import '../pages/settings/permissions_screen.dart';
import '../pages/legal/terms_screen.dart';
import '../pages/legal/privacy_screen.dart';
import '../pages/main_shell.dart';
import '../pages/school/account_center_screen.dart';
import '../pages/school/join_school_screen.dart';
import '../pages/school/open_school_screen.dart';
import '../pages/school/scan_screen.dart';
import '../pages/school/school_picker_screen.dart';
import '../providers/auth_provider.dart';
import '../providers/notification_provider.dart';
import '../school/school_link.dart';
import '../school/school_scope.dart';

abstract final class AppRoutePaths {
  static const splash = '/splash';
  static const schools = '/schools';
  static const openSchool = openSchoolPath;
  static const join = '/join';
  static const scan = '/scan';
  static const account = '/account';
  static const login = '/login';
  static const loginVerify = '/login/verify';
  static const register = '/register';
  static const registerVerify = '/register/verify';
  static const forgotPassword = '/forgot-password';
  static const resetPassword = '/reset-password';
  static const oauthWebView = '/oauth-webview';
  static const home = '/';
  static const notifications = '/notifications';
  static const teacherComments = '/teacher-comments';
  static const courseComments = '/teacher-comments/course';
  static const profile = '/profile';
  static const feedback = '/feedback';
  static const bindings = '/profile/bindings';
  static const permissions = '/settings/permissions';
  static const following = '/following';
  static const publicProfile = '/user/:userId';
  static const createPost = '/post/create';
  static const postDetail = '/post/:postId';
  static const terms = '/terms';
  static const privacy = '/privacy';
}

abstract final class AppRouteNames {
  static const splash = 'splash';
  static const login = 'login';
  static const loginVerify = 'login-verify';
  static const register = 'register';
  static const registerVerify = 'register-verify';
  static const forgotPassword = 'forgot-password';
  static const resetPassword = 'reset-password';
  static const oauthWebView = 'oauth-webview';
  static const home = 'home';
  static const notifications = 'notifications';
  static const teacherComments = 'teacher-comments';
  static const profile = 'profile';
  static const feedback = 'feedback';
  static const bindings = 'bindings';
  static const permissions = 'permissions';
  static const following = 'following';
  static const publicProfile = 'public-profile';
  static const createPost = 'create-post';
  static const postDetail = 'post-detail';
  static const terms = 'terms';
  static const privacy = 'privacy';
}

abstract final class AppRouteParams {
  static const postId = 'postId';
  static const userId = 'userId';
}

String buildPostDetailLocation(String postId) {
  return '/post/$postId';
}

String buildPublicProfileLocation(String userId) {
  return '/user/$userId';
}

final appRouterProvider = Provider<GoRouter>((ref) {
  // 切校后重建路由时使用指定的落地地址，不再读取系统启动时的旧深链。
  final pendingLocation = SchoolScope.instance.takePendingLocation();
  final isRebuilt = SchoolScope.instance.revision > 0;
  return GoRouter(
    initialLocation: pendingLocation ?? AppRoutePaths.splash,
    overridePlatformDefaultLocation: isRebuilt,
    refreshListenable: _RouterRefreshNotifier(ref),
    redirect: (context, state) {
      // 系统深链带有协议与主机，或明确写出学校；都先归到所属学校。
      if (state.uri.hasScheme || state.uri.path.startsWith('/s/')) {
        final link = SchoolLink.parse(state.uri);
        if (link != null) return link.landing;
        if (state.uri.path.startsWith('/s/')) return AppRoutePaths.schools;
      }

      final authAsync = ref.read(authControllerProvider);
      final path = state.uri.path;
      final isOAuthRoute = path == AppRoutePaths.oauthWebView;
      final isOAuthBindRoute =
          isOAuthRoute && state.uri.queryParameters['purpose'] == 'bind';
      final isAuthRoute = _authRoutes.contains(path);
      final isSplashRoute = path == AppRoutePaths.splash;
      final isPublicRoute = _isPublicRoute(path);

      // 认证初始化期间保留公开内容的深链，其他页面停留在启动页
      if (authAsync.isLoading) {
        return isPublicRoute || isSplashRoute ? null : AppRoutePaths.splash;
      }

      // 获取当前认证状态，如果没有值（比如出错），默认为未认证
      final authState = authAsync.asData?.value ?? AuthState.unauthenticated();
      final isAuthenticated = authState.status == AuthStatus.authenticated;

      if (isAuthenticated) {
        // 已登录：如果当前在启动页或认证页（登录/注册等），跳到主页。
        // 第三方绑定也使用 OAuth WebView，但它是已登录后的受保护流程。
        if (isSplashRoute || (isAuthRoute && !isOAuthBindRoute)) {
          return AppRoutePaths.home;
        }
        // 其他情况保持当前路径
        return null;
      }

      // 未登录：
      // 绑定流程必须依赖当前账号，未登录时不能直接进入绑定 WebView。
      if (isOAuthBindRoute) {
        return AppRoutePaths.login;
      }

      // 如果当前就在认证页或公开内容页，不需要跳转
      if (isAuthRoute || isPublicRoute) {
        return null;
      }

      // 如果当前在启动页或其他受保护页面，强制跳到登录页
      return AppRoutePaths.login;
    },
    routes: [
      GoRoute(
        path: AppRoutePaths.splash,
        name: AppRouteNames.splash,
        builder: (context, state) => const AuthLoadingScreen(),
      ),
      GoRoute(
        path: AppRoutePaths.schools,
        builder: (context, state) => const SchoolPickerScreen(),
      ),
      GoRoute(
        path: AppRoutePaths.openSchool,
        builder: (context, state) => OpenSchoolScreen(
          slug: state.uri.queryParameters['slug'] ?? legacySchoolSlug,
          location: state.uri.queryParameters['to'] ?? AppRoutePaths.home,
          isSupported: !state.uri.queryParameters.containsKey('unsupported'),
        ),
      ),
      GoRoute(
        path: AppRoutePaths.join,
        builder: (context, state) => const JoinSchoolScreen(),
      ),
      GoRoute(
        path: AppRoutePaths.scan,
        builder: (context, state) => const ScanScreen(),
      ),
      GoRoute(
        path: AppRoutePaths.account,
        builder: (context, state) => const AccountCenterScreen(),
      ),
      GoRoute(
        path: AppRoutePaths.login,
        name: AppRouteNames.login,
        builder: (context, state) => const LoginScreen(),
      ),
      GoRoute(
        path: AppRoutePaths.loginVerify,
        name: AppRouteNames.loginVerify,
        builder: (context, state) {
          final account = state.uri.queryParameters['account'];
          if (account == null || account.isEmpty) {
            return const LoginScreen();
          }
          return LoginVerifyScreen(account: account);
        },
      ),
      GoRoute(
        path: AppRoutePaths.register,
        name: AppRouteNames.register,
        builder: (context, state) => const RegisterScreen(),
      ),
      GoRoute(
        path: AppRoutePaths.registerVerify,
        name: AppRouteNames.registerVerify,
        builder: (context, state) {
          final registrationToken =
              state.uri.queryParameters['registrationToken'];
          final account = state.uri.queryParameters['account'];
          if (registrationToken == null || registrationToken.isEmpty) {
            return const LoginScreen();
          }
          return RegisterVerifyScreen(
            registrationToken: registrationToken,
            account: account,
          );
        },
      ),
      GoRoute(
        path: AppRoutePaths.forgotPassword,
        name: AppRouteNames.forgotPassword,
        builder: (context, state) => const ForgotPasswordScreen(),
      ),
      GoRoute(
        path: AppRoutePaths.resetPassword,
        name: AppRouteNames.resetPassword,
        builder: (context, state) => ResetPasswordScreen(
          initialToken: state.uri.queryParameters['token'],
          account: state.uri.queryParameters['account'],
        ),
      ),
      GoRoute(
        path: AppRoutePaths.oauthWebView,
        name: AppRouteNames.oauthWebView,
        pageBuilder: (context, state) {
          final provider = state.uri.queryParameters['provider'] ?? 'Github';
          final purpose = state.uri.queryParameters['purpose'] ?? 'login';
          return CupertinoPage<void>(
            key: ValueKey('oauth-webview:${state.uri}'),
            child: OAuthWebViewScreen(provider: provider, purpose: purpose),
          );
        },
      ),
      StatefulShellRoute.indexedStack(
        builder: (context, state, navigationShell) =>
            MainShell(navigationShell: navigationShell),
        branches: [
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: AppRoutePaths.home,
                name: AppRouteNames.home,
                builder: (context, state) => const HomeScreen(),
              ),
            ],
          ),
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: AppRoutePaths.teacherComments,
                name: AppRouteNames.teacherComments,
                builder: (context, state) => const TeacherCommentsScreen(),
              ),
            ],
          ),
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: AppRoutePaths.notifications,
                name: AppRouteNames.notifications,
                builder: (context, state) => NotificationScreen(
                  service: ref.watch(notificationServiceProvider),
                ),
              ),
            ],
          ),
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: AppRoutePaths.profile,
                name: AppRouteNames.profile,
                builder: (context, state) => const ProfileScreen(),
              ),
            ],
          ),
        ],
      ),
      GoRoute(
        path: AppRoutePaths.courseComments,
        builder: (context, state) => TeacherCommentsScreen(
          key: ValueKey(state.uri.queryParameters['courseName']),
          courseName: state.uri.queryParameters['courseName'] ?? '',
        ),
      ),
      GoRoute(
        path: AppRoutePaths.feedback,
        name: AppRouteNames.feedback,
        builder: (context, state) => const FeedbackScreen(),
      ),
      GoRoute(
        path: AppRoutePaths.bindings,
        name: AppRouteNames.bindings,
        builder: (context, state) => const BindingScreen(),
      ),
      GoRoute(
        path: AppRoutePaths.permissions,
        name: AppRouteNames.permissions,
        builder: (context, state) => const PermissionsScreen(),
      ),
      GoRoute(
        path: AppRoutePaths.following,
        name: AppRouteNames.following,
        builder: (context, state) {
          final tab = state.uri.queryParameters['tab'] ?? 'following';
          return FollowingScreen(initialTab: tab);
        },
      ),
      GoRoute(
        path: AppRoutePaths.publicProfile,
        name: AppRouteNames.publicProfile,
        builder: (context, state) {
          final userId = state.pathParameters[AppRouteParams.userId];
          if (userId == null || userId.isEmpty) {
            throw StateError('Public profile route missing userId');
          }
          return PublicProfileScreen(userId: userId);
        },
      ),
      GoRoute(
        path: AppRoutePaths.createPost,
        name: AppRouteNames.createPost,
        builder: (context, state) => const CreatePostScreen(),
      ),
      GoRoute(
        path: AppRoutePaths.postDetail,
        name: AppRouteNames.postDetail,
        builder: (context, state) {
          final postId = state.pathParameters[AppRouteParams.postId];
          if (postId == null || postId.isEmpty) {
            throw StateError('Post detail route missing postId');
          }
          return PostDetailScreen(postId: postId);
        },
      ),
      GoRoute(
        path: AppRoutePaths.terms,
        name: AppRouteNames.terms,
        builder: (context, state) => const TermsScreen(),
      ),
      GoRoute(
        path: AppRoutePaths.privacy,
        name: AppRouteNames.privacy,
        builder: (context, state) => const PrivacyScreen(),
      ),
    ],
  );
});

const _authRoutes = {
  AppRoutePaths.login,
  AppRoutePaths.loginVerify,
  AppRoutePaths.register,
  AppRoutePaths.registerVerify,
  AppRoutePaths.forgotPassword,
  AppRoutePaths.resetPassword,
  AppRoutePaths.oauthWebView,
  AppRoutePaths.join,
};

bool _isPublicRoute(String path) {
  // Legal pages are publicly accessible.
  if (path == AppRoutePaths.terms || path == AppRoutePaths.privacy) return true;
  if (const {
    AppRoutePaths.schools,
    AppRoutePaths.openSchool,
    AppRoutePaths.scan,
    AppRoutePaths.account,
  }.contains(path)) {
    return true;
  }
  if (path == AppRoutePaths.teacherComments ||
      path == AppRoutePaths.courseComments) {
    return true;
  }

  // Post detail pages (e.g. /post/abc123) are publicly viewable, but NOT /post/create.
  if (path == AppRoutePaths.createPost) return false;
  final postDetailPattern = RegExp(r'^/post/[^/]+$');
  if (postDetailPattern.hasMatch(path)) return true;

  // Public user profiles (e.g. /user/abc123) are publicly viewable.
  final publicProfilePattern = RegExp(r'^/user/[^/]+$');
  if (publicProfilePattern.hasMatch(path)) return true;

  return false;
}

class _RouterRefreshNotifier extends ChangeNotifier {
  _RouterRefreshNotifier(Ref ref) {
    _subscription = ref.listen(
      authControllerProvider,
      (previous, next) => notifyListeners(),
    );
  }

  late final ProviderSubscription _subscription;

  @override
  void dispose() {
    _subscription.close();
    super.dispose();
  }
}
