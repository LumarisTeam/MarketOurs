import 'dart:convert';
import 'dart:ui' as ui;

import 'package:dio/dio.dart';
import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:luamris_ui/luamris_ui.dart';

import 'app_skeletons.dart';
import '../services/auth_service.dart';
import '../services/error_messages.dart';
import '../l10n/app_localizations.dart';

const _kDisplayWidth = 280.0;

class SliderCaptcha extends StatefulWidget {
  const SliderCaptcha({
    super.key,
    required this.scene,
    required this.account,
    required this.onVerify,
    required this.onCancel,
  });

  final CaptchaScene scene;
  final String account;
  final void Function(String captchaToken) onVerify;
  final VoidCallback onCancel;

  @override
  State<SliderCaptcha> createState() => _SliderCaptchaState();
}

class _SliderCaptchaState extends State<SliderCaptcha> {
  final _authService = AuthService();
  CaptchaChallenge? _challenge;
  ui.Image? _bgImage;
  ui.Image? _puzzleImage;
  bool _loading = true;
  bool _verifying = false;
  bool _success = false;
  String? _error;
  double _sliderValue = 0;
  String get _channel => widget.account.contains('@') ? 'email' : 'sms';
  double get _maxOffset =>
      ((_challenge?.width ?? 300) - (_challenge?.puzzleWidth ?? 0)).toDouble();

  @override
  void dispose() {
    _bgImage?.dispose();
    _puzzleImage?.dispose();
    super.dispose();
  }

  @override
  void initState() {
    super.initState();
    _fetchChallenge();
  }

  Future<void> _fetchChallenge({String? message}) async {
    _bgImage?.dispose();
    _puzzleImage?.dispose();
    _bgImage = null;
    _puzzleImage = null;

    setState(() {
      _loading = true;
      _error = message;
      _challenge = null;
      _sliderValue = 0;
      _success = false;
    });
    ui.Image? background;
    ui.Image? puzzle;
    try {
      final challenge = await _fetchChallengeWithRetry();
      background = await _decodeBase64(challenge.backgroundImage);
      puzzle = await _decodeBase64(challenge.puzzleImage);
      if (!mounted) return;

      setState(() {
        _challenge = challenge;
        _bgImage = background;
        _puzzleImage = puzzle;
        _loading = false;
      });
      background = puzzle = null;
    } catch (error) {
      if (mounted) {
        setState(() {
          _loading = false;
          _error = _errorMessage(
            error,
            AppLocalizations.of(context).captchaFailed,
          );
        });
      }
    } finally {
      background?.dispose();
      puzzle?.dispose();
    }
  }

  Future<CaptchaChallenge> _fetchChallengeWithRetry() async {
    try {
      return await _authService.getCaptchaChallenge(
        scene: widget.scene,
        channel: _channel,
      );
    } on DioException catch (error) {
      final isTransient =
          error.type == DioExceptionType.connectionTimeout ||
          error.type == DioExceptionType.receiveTimeout ||
          error.type == DioExceptionType.connectionError;
      if (!isTransient || !mounted) rethrow;
      return _authService.getCaptchaChallenge(
        scene: widget.scene,
        channel: _channel,
      );
    }
  }

  Future<ui.Image> _decodeBase64(String base64) async {
    final codec = await ui.instantiateImageCodec(base64Decode(base64));
    try {
      return (await codec.getNextFrame()).image;
    } finally {
      codec.dispose();
    }
  }

  String _errorMessage(Object error, String fallback) {
    return extractErrorFromException(error, fallback: fallback);
  }

  Future<void> _verify() async {
    if (_challenge == null || _verifying || _success) return;
    if (_sliderValue < 2) {
      setState(() => _sliderValue = 0);
      return;
    }

    setState(() => _verifying = true);
    try {
      final token = await _authService.verifyCaptcha(
        token: _challenge!.token,
        x: _sliderValue.round(),
        scene: widget.scene,
        channel: _channel,
      );
      if (mounted) {
        setState(() => _success = true);
        Future.delayed(const Duration(milliseconds: 500), () {
          if (mounted) widget.onVerify(token);
        });
      }
    } catch (error) {
      if (mounted) {
        final message = _errorMessage(
          error,
          AppLocalizations.of(context).captchaVerifyFailed,
        );
        setState(() => _verifying = false);
        await _fetchChallenge(message: message);
      }
    }
  }

  @override
  Widget build(BuildContext context) => LayoutBuilder(
    builder: (context, constraints) =>
        _buildContent(context, constraints.constrainWidth(_kDisplayWidth)),
  );

  Widget _buildContent(BuildContext context, double width) {
    // Designed to be rendered as the content of `showMcDialog`, which supplies
    // the glass surface, title and message.
    return Column(
      mainAxisSize: MainAxisSize.min,
      children: [
        if (_error != null) ...[
          Container(
            padding: const EdgeInsets.symmetric(
              horizontal: McSpacing.sm,
              vertical: McSpacing.xs,
            ),
            decoration: BoxDecoration(
              color: context.mc.destructive.withValues(alpha: 0.1),
              borderRadius: BorderRadius.circular(McRadii.md),
            ),
            child: Text(
              _error!,
              style: McTextStyles.footnote(context)
                  .copyWith(color: context.mc.destructive),
            ),
          ),
          const SizedBox(height: McSpacing.sm),
        ],
        AppSkeletonGate(
          isLoading: _loading,
          skeletonBuilder: (_) => Column(
            children: [
              AppMediaSkeleton(
                width: width,
                height: 140,
                borderRadius: BorderRadius.circular(McRadii.md),
                shimmerDelay: Duration.zero,
              ),
              const SizedBox(height: McSpacing.md),
              AppMediaSkeleton(
                width: width,
                height: 44,
                borderRadius: BorderRadius.circular(McRadii.md),
                shimmerDelay: Duration.zero,
              ),
            ],
          ),
          childBuilder: (_) =>
              _challenge != null && _bgImage != null && _puzzleImage != null
              ? Column(
                  children: [
                    _CaptchaCanvas(
                      challenge: _challenge!,
                      bgImage: _bgImage!,
                      puzzleImage: _puzzleImage!,
                      offset: _sliderValue,
                      width: width,
                    ),
                    const SizedBox(height: McSpacing.md),
                    _buildSlider(width),
                  ],
                )
              : const SizedBox.shrink(),
        ),
        const SizedBox(height: McSpacing.sm),
        if (!_loading)
          Row(
            children: [
              Expanded(
                child: McButton.ghost(
                  size: McButtonSize.large,
                  padding: const EdgeInsets.symmetric(horizontal: McSpacing.xs),
                  expand: true,
                  onPressed: _verifying ? null : () => _fetchChallenge(),
                  child: Text(AppLocalizations.of(context).captchaRefreshLabel),
                ),
              ),
              Expanded(
                child: McButton.ghost(
                  size: McButtonSize.large,
                  padding: const EdgeInsets.symmetric(horizontal: McSpacing.xs),
                  expand: true,
                  onPressed: widget.onCancel,
                  child: Text(AppLocalizations.of(context).cancel),
                ),
              ),
            ],
          ),
      ],
    );
  }

  Widget _buildSlider(double width) {
    final progress = _sliderValue / _maxOffset;
    final travel = (width - 48).clamp(1.0, double.infinity);
    final knobLeft = progress * travel;

    return SizedBox(
      width: width,
      height: 48,
      child: Stack(
        children: [
          Container(
            width: width,
            height: 48,
            decoration: BoxDecoration(
              // The muted fill has no visible edge on Liquid Glass.
              color: McGlass.isInside(context)
                  ? McGlass.trackFillOf(context)
                  : context.mc.muted.withValues(alpha: 0.6),
              borderRadius: BorderRadius.circular(McRadii.lg),
            ),
            clipBehavior: Clip.hardEdge,
            child: Stack(
              children: [
                Positioned.fill(
                  child: Align(
                    alignment: Alignment.centerLeft,
                    child: FractionallySizedBox(
                      widthFactor: progress,
                      child: Container(
                        decoration: BoxDecoration(
                          color: context.mc.primary.withValues(alpha: 0.2),
                          borderRadius: BorderRadius.circular(McRadii.lg),
                        ),
                      ),
                    ),
                  ),
                ),
                if (!_success && !_verifying)
                  Center(
                    child: Text(
                      AppLocalizations.of(context).captchaDragComplete,
                      style: McTextStyles.footnote(context)
                          .copyWith(color: context.mc.tertiaryLabel),
                    ),
                  ),
              ],
            ),
          ),
          Positioned(
            left: knobLeft,
            top: 0,
            child: GestureDetector(
              onHorizontalDragUpdate: _verifying || _success
                  ? null
                  : (details) {
                      setState(() {
                        _sliderValue =
                            (_sliderValue +
                                    details.delta.dx * _maxOffset / travel)
                                .clamp(0.0, _maxOffset);
                      });
                    },
              onHorizontalDragCancel: () => setState(() => _sliderValue = 0),
              onHorizontalDragEnd: _verifying || _success
                  ? null
                  : (details) => _verify(),
              child: Container(
                width: 48,
                height: 48,
                decoration: BoxDecoration(
                  color: context.mc.primary,
                  borderRadius: BorderRadius.circular(McRadii.lg),
                  boxShadow: [
                    BoxShadow(
                      color: context.mc.primary.withValues(alpha: 0.3),
                      blurRadius: 8,
                      offset: const Offset(0, 2),
                    ),
                  ],
                ),
                child: Center(
                  child: _verifying && !_success
                      ? const CupertinoActivityIndicator(
                          color: CupertinoColors.white,
                        )
                      : _success
                      ? const Text(
                          '✓',
                          style: TextStyle(
                            color: CupertinoColors.white,
                            fontSize: 18,
                            fontWeight: FontWeight.bold,
                          ),
                        )
                      : const Icon(
                          CupertinoIcons.chevron_right,
                          color: CupertinoColors.white,
                          size: 22,
                        ),
                ),
              ),
            ),
          ),
        ],
      ),
    );
  }
}

class _CaptchaCanvas extends StatelessWidget {
  const _CaptchaCanvas({
    required this.challenge,
    required this.bgImage,
    required this.puzzleImage,
    required this.offset,
    required this.width,
  });

  final CaptchaChallenge challenge;
  final ui.Image bgImage;
  final ui.Image puzzleImage;
  final double offset;
  final double width;

  @override
  Widget build(BuildContext context) {
    final scale = width / challenge.width;
    final displayHeight = challenge.height * scale;

    return SizedBox(
      width: width,
      height: displayHeight,
      child: ClipRRect(
        borderRadius: BorderRadius.circular(McRadii.md),
        child: CustomPaint(
          painter: _CaptchaPainter(
            bgImage: bgImage,
            puzzleImage: puzzleImage,
            puzzleWidth: challenge.puzzleWidth.toDouble(),
            puzzleHeight: challenge.puzzleHeight.toDouble(),
            puzzleY: challenge.puzzleY.toDouble(),
            offset: offset,
            scale: scale,
          ),
        ),
      ),
    );
  }
}

class _CaptchaPainter extends CustomPainter {
  final ui.Image bgImage;
  final ui.Image puzzleImage;
  final double puzzleWidth;
  final double puzzleHeight;
  final double puzzleY;
  final double offset;
  final double scale;

  _CaptchaPainter({
    required this.bgImage,
    required this.puzzleImage,
    required this.puzzleWidth,
    required this.puzzleHeight,
    required this.puzzleY,
    required this.offset,
    required this.scale,
  });

  @override
  void paint(Canvas canvas, Size size) {
    canvas.drawImageRect(
      bgImage,
      Rect.fromLTWH(0, 0, bgImage.width.toDouble(), bgImage.height.toDouble()),
      Rect.fromLTWH(0, 0, size.width, size.height),
      Paint(),
    );

    final pw = puzzleWidth * scale;
    final ph = puzzleHeight * scale;
    final px = offset * scale;
    final py = puzzleY * scale;

    canvas.drawImageRect(
      puzzleImage,
      Rect.fromLTWH(0, 0, puzzleWidth, puzzleHeight),
      Rect.fromLTWH(px, py, pw, ph),
      Paint(),
    );
  }

  @override
  bool shouldRepaint(_CaptchaPainter oldDelegate) {
    return offset != oldDelegate.offset || bgImage != oldDelegate.bgImage;
  }
}
