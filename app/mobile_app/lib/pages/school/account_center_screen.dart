import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:mobile_app/l10n/app_localizations.dart';

import '../../components/app_skeletons.dart';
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
    if (target == null) return;
    if (reason.isEmpty) {
      await McFeedback.showError(context, message: strings.reasonRequired);
      return;
    }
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
    if (_schools.isEmpty) return;
    final reason = _reason.text.trim();
    if (reason.isEmpty) {
      await McFeedback.showError(context, message: strings.reasonRequired);
      return;
    }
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
    if (statement.isEmpty) {
      await McFeedback.showError(context, message: strings.reasonRequired);
      return;
    }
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
    final showMemberLoading = overview == null && _hasMemberSession && _busy;
    final showMemberRetry = overview == null && _hasMemberSession && !_busy;
    return McPageScaffold(
      title: strings.account,
      navigationBarStyle: McNavigationBarStyle.compact,
      maxContentWidth: McResponsive.readableMaxWidth(context, fallback: 720),
      onRefresh: overview != null ? () => _run(_load) : null,
      slivers: [
        AppSliverSkeletonGate(
          isLoading: showMemberLoading,
          skeletonSliverBuilder: (context) => SliverToBoxAdapter(
            child: McResponsiveCenter(
              maxWidth: McResponsive.readableMaxWidth(context, fallback: 720),
              padding: McResponsive.sliverPagePadding(context),
              child: Semantics(
                label: AppLocalizations.of(context).postLoading,
                child: const SectionListSkeleton(
                  itemCount: 2,
                  hasLeading: false,
                  lines: 2,
                ),
              ),
            ),
          ),
          sliverBuilder: (context) => showMemberRetry
              ? McSliverCenter(
                  child: McEmpty.retry(
                    title: strings.account,
                    onRetry: () => _run(_load),
                    retryLabel: strings.retry,
                    card: false,
                  ),
                )
              : SliverToBoxAdapter(
                  child: McResponsiveCenter(
                    maxWidth: McResponsive.readableMaxWidth(
                      context,
                      fallback: 720,
                    ),
                    padding: McResponsive.sliverPagePadding(context),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.stretch,
                      children: overview != null
                          ? _details(context, strings, overview)
                          : _login(context, strings),
                    ),
                  ),
                ),
        ),
      ],
    );
  }

  List<Widget> _login(BuildContext context, SchoolStrings strings) {
    final l10n = AppLocalizations.of(context);
    return [
      McFormSection(
        header: Text(strings.account),
        footer: Text(strings.accountLoginHint),
        labelWidth: 72,
        children: [
          McField.text(
            controller: _account,
            label: l10n.authAccount,
            placeholder: l10n.authAccount,
            enabled: !_busy,
          ),
          PasswordFormField(
            controller: _password,
            label: l10n.authPassword,
            placeholder: l10n.validatorPasswordRequired,
          ),
        ],
      ),
      const SizedBox(height: McSpacing.xl),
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
    final hasOtherSchools = _schools.isNotEmpty;
    final isSuspended = overview.memberStatus == 'Suspended';
    final canTransfer = !_busy && hasOtherSchools && _target != null;
    final canLeave = !_busy && hasOtherSchools && pending == null;
    final showReasonForm = hasSchool && (hasOtherSchools || isSuspended);

    return [
      McSection(
        header: Text(strings.current),
        footer: hasSchool && !hasOtherSchools
            ? Text(strings.onlyOneSchoolHint)
            : null,
        children: [
          McListTile(
            leading: Icon(
              CupertinoIcons.building_2_fill,
              color: hasSchool ? context.mc.primary : context.mc.secondaryLabel,
            ),
            title: Text(overview.name ?? strings.noSchool),
            trailing: hasSchool
                ? _MemberStatusBadge(
                    status: overview.memberStatus,
                    label: strings.memberStatus(overview.memberStatus),
                  )
                : null,
          ),
        ],
      ),
      if (_transfers.isNotEmpty) ...[
        const SizedBox(height: McSpacing.xl),
        McSection(
          header: Text(strings.transfer),
          children: [
            for (final item in _transfers)
              McListTile(
                leading: Icon(
                  CupertinoIcons.arrow_right_arrow_left_circle_fill,
                  color: item.isPending
                      ? context.mc.warning
                      : context.mc.primary,
                ),
                title: Text(strings.transferStatus(item.status)),
                subtitle: Text([item.reason, ?item.decisionReason].join(' · ')),
                trailing: item.isPending
                    ? McButton.ghost(
                        size: McButtonSize.small,
                        padding: const EdgeInsets.symmetric(vertical: 6),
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
      ],
      if (hasSchool && pending == null && hasOtherSchools) ...[
        const SizedBox(height: McSpacing.xl),
        McSection(
          header: Text(strings.targetSchool),
          footer: Text(strings.transferHint),
          children: [
            for (final school in _schools)
              McListTile(
                leading: Icon(
                  CupertinoIcons.building_2_fill,
                  color: _target?.slug == school.slug
                      ? context.mc.primary
                      : context.mc.secondaryLabel,
                ),
                title: Text(school.name),
                subtitle: school.region?.isNotEmpty == true
                    ? Text(school.region!)
                    : null,
                selected: _target?.slug == school.slug,
                trailing: _target?.slug == school.slug
                    ? Icon(
                        CupertinoIcons.check_mark_circled_solid,
                        color: context.mc.primary,
                        size: 20,
                      )
                    : null,
                onTap: () => setState(() => _target = school),
              ),
          ],
        ),
      ],
      if (showReasonForm) ...[
        const SizedBox(height: McSpacing.xl),
        McFormSection(
          header: Text(strings.reason),
          children: [
            McField.text(
              controller: _reason,
              placeholder: strings.reasonPlaceholder,
              minLines: 2,
              maxLines: 4,
              maxLength: 512,
              enabled: !_busy,
            ),
            if (_target?.joinPolicy == 'Invite')
              McField.text(
                controller: _invite,
                label: strings.inviteCode,
                placeholder: strings.inviteCode,
                enabled: !_busy,
              ),
          ],
        ),
      ],
      if (hasSchool) ...[
        const SizedBox(height: McSpacing.xl),
        Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          spacing: McSpacing.sm,
          children: [
            if (pending == null)
              McButton.primary(
                expand: true,
                onPressed: canTransfer ? () => _applyTransfer(strings) : null,
                child: Text(strings.applyTransfer),
              ),
            if (isSuspended)
              McButton.secondary(
                expand: true,
                onPressed: _busy ? null : () => _appeal(strings),
                child: Text(strings.appeal),
              ),
            McButton.danger(
              expand: true,
              onPressed: canLeave ? () => _leave(strings) : null,
              child: Text(strings.leave),
            ),
          ],
        ),
      ],
    ];
  }
}

class _MemberStatusBadge extends StatelessWidget {
  const _MemberStatusBadge({required this.status, required this.label});

  final String? status;
  final String label;

  @override
  Widget build(BuildContext context) {
    return switch (status) {
      'Active' => McBadge.success(child: Text(label)),
      'Suspended' => McBadge.error(child: Text(label)),
      _ => McBadge.neutral(child: Text(label)),
    };
  }
}
