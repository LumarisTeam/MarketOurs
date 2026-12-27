import 'dart:async';

import 'package:app_links/app_links.dart';
import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:material_ui/material_ui.dart' show IconButton;

import '../../l10n/app_localizations.dart';

import 'package:go_router/go_router.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../providers/auth_provider.dart';
import '../../school/school_scope.dart';
import '../../school/school_service.dart';
import '../../router/app_router.dart';
import '../../services/auth_service.dart';
import '../../services/error_messages.dart';
import '../../ui/app_responsive.dart';
import '../../utils/oauth_providers.dart';
import '../school/join_school_screen.dart';

class OAuthWebViewScreen extends ConsumerStatefulWidget {
  const OAuthWebViewScreen({
    super.key,
    required this.provider,
    this.purpose = 'login',
  });

  final String provider;
  final String purpose;

  @override
  ConsumerState<OAuthWebViewScreen> createState() => _OAuthWebViewScreenState();
}

class _OAuthWebViewScreenState extends ConsumerState<OAuthWebViewScreen> {
  // Remember previously handled or pre-existing callback URIs so neither
  // iOS AppLinks' sticky initialLink nor OS redeliveries can replay an old
  // OAuth session when switching providers (e.g. Google -> GitHub).
  static final Set<String> _consumedCallbackUris = <String>{};

  final AppLinks _appLinks = AppLinks();
  StreamSubscription<Uri>? _linkSubscription;
  bool _isLaunching = true;
  bool _awaitingCallback = false;
  bool _callbackHandled = false;
  String? _statusMessage;

  @override
  void initState() {
    super.initState();
    _listenForCallback();
    WidgetsBinding.instance.addPostFrameCallback((_) => _startOAuth());
  }

  @override
  void dispose() {
    _linkSubscription?.cancel();
    super.dispose();
  }

  void _listenForCallback() {
    _linkSubscription = _appLinks.uriLinkStream.listen(
      _handleIncomingUri,
      onError: (_) {
        if (mounted && !_callbackHandled) {
          setState(
            () =>
                _statusMessage = AppLocalizations.of(context)
                    .oauthWebViewCantReceive,
          );
        }
      },
    );
  }

  Future<void> _startOAuth() async {
    setState(() {
      _isLaunching = true;
      _statusMessage = null;
    });

    try {
      // Mark any stale deep links from earlier OAuth attempts as consumed
      // before opening the browser for this new attempt.
      final previousInitial = await _appLinks.getInitialLink();
      if (previousInitial != null && AuthService.isOAuthCallback(previousInitial)) {
        _consumedCallbackUris.add(previousInitial.toString());
      }
      final previousLatest = await _appLinks.getLatestLink();
      if (previousLatest != null && AuthService.isOAuthCallback(previousLatest)) {
        _consumedCallbackUris.add(previousLatest.toString());
      }

      if (!mounted || _callbackHandled) return;

      final loginUrl = await _buildLoginUrl();
      _awaitingCallback = true;
      final launched = await launchUrl(
        Uri.parse(loginUrl),
        mode: LaunchMode.externalApplication,
      );

      if (!mounted || _callbackHandled) return;

      setState(() {
        _isLaunching = false;
        _statusMessage = launched
            ? null
            : AppLocalizations.of(context).oauthWebViewCantOpenBrowser;
      });
    } catch (_) {
      if (!mounted || _callbackHandled) return;
      setState(() {
        _isLaunching = false;
        _statusMessage = AppLocalizations.of(context).oauthWebViewCantInitiate;
      });
    }
  }

  /// 本次发起的校验值；从其他途径得到的回跳没有它，不能兑换。
  String? _codeVerifier;

  Future<String> _buildLoginUrl() async {
    final verifier = _codeVerifier = AuthService.createOAuthVerifier();
    if (widget.purpose == 'bind') {
      return ref
          .read(schoolServiceProvider)
          .bindIdentity(
            widget.provider,
            AuthService.mobileOAuthCallbackUrl,
            codeVerifier: verifier,
          );
    }

    return AuthService().buildExternalLoginUrl(
      provider: widget.provider,
      returnUrl: AuthService.mobileOAuthCallbackUrl,
      codeVerifier: verifier,
    );
  }

  void _handleIncomingUri(Uri uri) {
    if (!_awaitingCallback ||
        _callbackHandled ||
        !AuthService.isOAuthCallback(uri)) {
      return;
    }

    final rawUri = uri.toString();
    if (_consumedCallbackUris.contains(rawUri)) {
      return;
    }

    // If the server returned the provider that completed auth, make sure it
    // matches the provider this screen initiated.
    final callbackProvider = uri.queryParameters['provider'];
    if (callbackProvider != null &&
        callbackProvider.isNotEmpty &&
        callbackProvider.toLowerCase() != widget.provider.toLowerCase()) {
      return;
    }

    _consumedCallbackUris.add(rawUri);
    _callbackHandled = true;
    _handleCallback(uri);
  }

  void _handleCallback(Uri uri) {
    final rawErrorCode = uri.queryParameters['errorCode'];
    final parsedErrorCode = rawErrorCode != null
        ? int.tryParse(rawErrorCode)
        : null;
    final error = uri.queryParameters['error'];
    if ((parsedErrorCode != null && parsedErrorCode != 0) || error != null) {
      _fail(
        errorMessageFromCode(
          parsedErrorCode ?? AppErrorCodes.oauthCodeInvalid,
        ),
      );
      return;
    }

    final verifier = _codeVerifier;
    _codeVerifier = null;
    if (widget.purpose == 'bind') {
      // 授权可能由别的浏览器完成；只有本页持有校验值，确认后才会写入。
      final code = uri.queryParameters['bindCode'];
      if (code == null || verifier == null) {
        _fail(AppLocalizations.of(context).oauthWebViewLoginFailed);
      } else {
        _confirmBinding(code, verifier);
      }
      return;
    }

    // 只接受本校的一次性兑换码；令牌从不来自地址。
    final code = uri.queryParameters['authCode'];
    if (code == null ||
        verifier == null ||
        uri.queryParameters['school'] != SchoolScope.instance.slug) {
      _fail(AppLocalizations.of(context).oauthWebViewLoginFailed);
      return;
    }
    _exchangeCode(code, verifier);
  }

  Future<void> _confirmBinding(String code, String verifier) async {
    try {
      await ref
          .read(schoolServiceProvider)
          .confirmBinding(code, codeVerifier: verifier);
    } catch (error) {
      if (mounted) _fail(extractErrorFromException(error));
      return;
    }
    if (mounted) await _handleBindSuccess();
  }

  Future<void> _handleBindSuccess() async {
    try {
      await ref.read(authControllerProvider.notifier).refreshProfile();
      if (!mounted) return;
      await McFeedback.showSuccess(
        context,
        message: AppLocalizations.of(context).commentBindingSuccess,
      );
      if (!mounted) return;
      context.pop();
    } catch (_) {
      if (!mounted) return;
      _fail(AppLocalizations.of(context).commentBindingSuccessRefreshFailed);
    }
  }

  Future<void> _exchangeCode(String code, String verifier) async {
    try {
      final notifier = ref.read(authControllerProvider.notifier);
      final success = await notifier.handleOAuthCode(
        code,
        codeVerifier: verifier,
      );

      if (!mounted) return;

      if (success) {
        await McFeedback.showSuccess(
          context,
          message: AppLocalizations.of(context).authLoginSuccess,
        );
        if (!mounted) return;
        context.go(AppRoutePaths.home);
      } else if (!openPendingEnrollment(context, notifier)) {
        final authState = ref.read(authControllerProvider).asData?.value;
        final errorMessage = authState?.errorMessage;
        _fail(errorMessage ?? AppLocalizations.of(context).authLoginFailed);
      }
    } catch (_) {
      if (!mounted) return;
      _fail(AppLocalizations.of(context).authLoginFailed);
    }
  }

  void _fail(String message) {
    McFeedback.showError(context, message: message);
    if (mounted) {
      context.pop();
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final providerLabel =
        findOAuthProviderMeta(widget.provider)?.localizedLabel(l10n) ??
        widget.provider;
    final title = widget.purpose == 'bind'
        ? l10n.oauthBindProvider(providerLabel)
        : l10n.oauthLoginProvider(providerLabel);

    return McPageScaffold.builder(
      title: title,
      leading: McGlassActionGroup(
        children: [
          IconButton(
            icon: const Icon(CupertinoIcons.xmark),
            tooltip: l10n.close,
            onPressed: () => context.pop(),
          ),
        ],
      ),
      bodyBuilder: (context, safePadding) => Center(
        child: SingleChildScrollView(
          padding: AppResponsive.pagePadding(context) + safePadding,
          child: ConstrainedBox(
            constraints: const BoxConstraints(maxWidth: 460),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                const CupertinoActivityIndicator(radius: 16),
                const SizedBox(height: McSpacing.md),
                Text(
                  _isLaunching
                      ? l10n.oauthWebViewOpenBrowser
                      : l10n.oauthWebViewAuthorizeInBrowser,
                  textAlign: TextAlign.center,
                  style: McTextStyles.sectionTitle(context),
                ),
                const SizedBox(height: McSpacing.xs),
                Text(
                  _statusMessage ?? l10n.oauthWebViewAutoReturn,
                  textAlign: TextAlign.center,
                  style: context.mc.textMuted,
                ),
                const SizedBox(height: McSpacing.xl),
                McButton.primary(
                  onPressed: _isLaunching ? null : _startOAuth,
                  expand: true,
                  child: Text(
                    _isLaunching
                        ? AppLocalizations.of(context).oauthWebViewOpening
                        : AppLocalizations.of(context).oauthWebViewReopen,
                  ),
                ),
                const SizedBox(height: McSpacing.sm),
                McButton.ghost(
                  size: McButtonSize.large,
                  onPressed: () => context.pop(),
                  expand: true,
                  child: Text(AppLocalizations.of(context).cancel),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
