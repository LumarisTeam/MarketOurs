import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:mobile_app/l10n/app_localizations.dart';

import '../../providers/auth_provider.dart';
import '../../router/app_router.dart';
import '../../school/school_models.dart';
import '../../school/school_scope.dart';
import '../../school/school_service.dart';
import '../../school/school_strings.dart';
import '../../services/error_messages.dart';
import '../auth/password_form_field.dart';

/// 平台账号：转校、离校与申诉。已登录时使用学校会话；否则单独验证账号，
/// 得到的令牌只保存在本页内存中，不能读取任何校内内容。
class AccountCenterScreen extends ConsumerStatefulWidget {
  const AccountCenterScreen({super.key});

  @override
  ConsumerState<AccountCenterScreen> createState() =>
      _AccountCenterScreenState();
}

class _AccountCenterScreenState extends ConsumerState<AccountCenterScreen> {
  final _account = TextEditingController();
  final _password = TextEditingController();
  final _reason = TextEditingController();
  final _invite = TextEditingController();

  String? _token;
  AccountOverview? _overview;
  List<TransferRequest> _transfers = const [];
  List<SchoolInfo> _schools = const [];
  SchoolInfo? _target;
  bool _busy = false;

  SchoolService get _service => ref.read(schoolServiceProvider);

  bool get _hasMemberSession =>
      ref.read(authControllerProvider).asData?.value.status ==
      AuthStatus.authenticated;

  @override
  void initState() {
    super.initState();
    if (_hasMemberSession) {
      WidgetsBinding.instance.addPostFrameCallback((_) => _run(_load));
    }
  }

  @override
  void dispose() {
    _account.dispose();
    _password.dispose();
    _reason.dispose();
    _invite.dispose();
    super.dispose();
  }

  Future<bool> _run(Future<void> Function() action) async {
    if (_busy) return false;
    setState(() => _busy = true);
    try {
      await action();
      return true;
    } catch (error) {
      if (mounted) {
        await McFeedback.showError(
          context,
          message: extractErrorFromException(error),
        );
      }
      return false;
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _load() async {
    final overview = await _service.overview(accountToken: _token);
    final transfers = await _service.transfers(accountToken: _token);
    final schools = await _service.directory();
    if (!mounted) return;
    setState(() {
      _overview = overview;
      _transfers = transfers;
      _schools = [
        for (final school in schools)
          if (school.slug != overview.slug) school,
      ];
    });
  }

  Future<void> _signIn() => _run(() async {
    final token = await _service.accountLogin(
      _account.text.trim(),
      _password.text,
    );
    _password.clear();
    _token = token.accessToken;
    await _load();
  });

  Future<bool> _confirm(String title, String message) async =>
      await showMcConfirmDialog(
        context: context,
        title: title,
        message: message,
        cancelText: SchoolStrings.of(context).cancel,
        confirmText: SchoolStrings.of(context).confirm,
        destructive: true,
      ) ??
      false;

  Future<void> _applyTransfer(SchoolStrings strings) async {
    final target = _target, reason = _reason.text.trim();
    if (target == null || reason.isEmpty) return;
    if (!await _confirm(strings.applyTransfer, strings.transferHint)) return;
    await _run(() async {
      await _service.applyTransfer(
        targetSlug: target.slug,
        reason: reason,
        inviteCode: _invite.text.trim().isEmpty ? null : _invite.text.trim(),
        accountToken: _token,
      );
      _reason.clear();
      await _load();
    });
  }

  Future<void> _leave(SchoolStrings strings) async {
    final reason = _reason.text.trim();
    if (reason.isEmpty) return;
    if (!await _confirm(strings.leave, strings.leaveHint)) return;
    final left = await _run(() => _service.leave(reason, accountToken: _token));
    if (!left || !mounted) return;
    if (_hasMemberSession) {
      await ref
          .read(authControllerProvider.notifier)
          .logout(location: AppRoutePaths.login);
    } else {
      await _run(_load);
    }
  }

  Future<void> _appeal(SchoolStrings strings) async {
    final statement = _reason.text.trim();
    final slug = _overview?.slug ?? SchoolScope.instance.slug;
    if (statement.isEmpty) return;
    final sent = await _run(
      () => _service.appealSuspension(
        slug: slug,
        statement: statement,
        accountToken: _token,
      ),
    );
    if (!sent || !mounted) return;
    _reason.clear();
    await McFeedback.showSuccess(context, message: strings.appealSent);
  }

  @override
  Widget build(BuildContext context) {
    final strings = SchoolStrings.of(context);
    final overview = _overview;
    return McPageScaffold(
      title: strings.account,
      navigationBarStyle: McNavigationBarStyle.compact,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        spacing: McSpacing.md,
        children: overview != null
            ? _details(context, strings, overview)
            : _hasMemberSession
            ? [
                if (_busy)
                  Center(
                    child: McLoading(
                      title: AppLocalizations.of(context).postLoading,
                    ),
                  )
                else
                  McButton.secondary(
                    expand: true,
                    onPressed: () => _run(_load),
                    child: Text(strings.retry),
                  ),
              ]
            : _login(context, strings),
      ),
    );
  }

  List<Widget> _login(BuildContext context, SchoolStrings strings) {
    final l10n = AppLocalizations.of(context);
    return [
      Text(strings.accountLoginHint, style: McTextStyles.footnote(context)),
      McFormSection(
        children: [
          McField.text(controller: _account, label: l10n.authAccount),
          PasswordFormField(
            controller: _password,
            label: l10n.authPassword,
            placeholder: l10n.validatorPasswordRequired,
          ),
        ],
      ),
      McButton.primary(
        expand: true,
        loading: _busy,
        onPressed: _busy ? null : _signIn,
        child: Text(l10n.authLogin),
      ),
    ];
  }

  List<Widget> _details(
    BuildContext context,
    SchoolStrings strings,
    AccountOverview overview,
  ) {
    final pending = _transfers.where((item) => item.isPending).firstOrNull;
    final hasSchool = overview.slug != null;
    return [
      McSection(
        header: Text(strings.current),
        children: [
          McListTile(
            title: Text(overview.name ?? strings.noSchool),
            subtitle: hasSchool
                ? Text(strings.memberStatus(overview.memberStatus))
                : null,
          ),
        ],
      ),
      if (_transfers.isNotEmpty)
        McSection(
          header: Text(strings.transfer),
          children: [
            for (final item in _transfers)
              McListTile(
                title: Text(strings.transferStatus(item.status)),
                subtitle: Text([item.reason, ?item.decisionReason].join(' · ')),
                trailing: item.isPending
                    ? McButton.ghost(
                        onPressed: _busy
                            ? null
                            : () => _run(() async {
                                await _service.cancelTransfer(
                                  item.id,
                                  accountToken: _token,
                                );
                                await _load();
                              }),
                        child: Text(strings.cancelTransfer),
                      )
                    : null,
              ),
          ],
        ),
      if (hasSchool && pending == null && _schools.isNotEmpty)
        McSection(
          header: Text(strings.targetSchool),
          footer: Text(strings.transferHint),
          children: [
            for (final school in _schools)
              McListTile(
                title: Text(school.name),
                selected: _target?.slug == school.slug,
                onTap: () => setState(() => _target = school),
              ),
          ],
        ),
      if (hasSchool)
        McFormSection(
          children: [
            McField.text(
              controller: _reason,
              label: strings.reason,
              maxLength: 512,
            ),
            if (_target?.joinPolicy == 'Invite')
              McField.text(controller: _invite, label: strings.inviteCode),
          ],
        ),
      if (hasSchool && pending == null)
        McButton.primary(
          expand: true,
          onPressed: _busy || _target == null
              ? null
              : () => _applyTransfer(strings),
          child: Text(strings.applyTransfer),
        ),
      if (overview.memberStatus == 'Suspended')
        McButton.secondary(
          expand: true,
          onPressed: _busy ? null : () => _appeal(strings),
          child: Text(strings.appeal),
        ),
      if (hasSchool)
        McButton.ghost(
          expand: true,
          onPressed: _busy ? null : () => _leave(strings),
          child: Text(
            strings.leave,
            style: TextStyle(color: context.mc.destructive),
          ),
        ),
    ];
  }
}
