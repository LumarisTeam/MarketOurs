import 'package:flutter/widgets.dart';

/// 多学校界面文案；中文以外的语言使用英文。
class SchoolStrings {
  const SchoolStrings._(this._zh);

  static SchoolStrings of(BuildContext context) =>
      SchoolStrings._(Localizations.localeOf(context).languageCode == 'zh');

  final bool _zh;

  String _t(String zh, String en) => _zh ? zh : en;

  String get choose => _t('选择学校', 'Choose a school');
  String get chooseHint =>
      _t('每所学校的内容与成员相互独立', 'Each school has its own content and members');
  String get current => _t('当前学校', 'Current school');
  String get signedIn => _t('已登录', 'Signed in');
  String get none => _t('没有可选择的学校', 'No schools available');
  String get retry => _t('重试', 'Retry');
  String get scan => _t('扫码打开', 'Scan a code');
  String get scanHint => _t('扫描本应用的分享二维码', 'Scan a share code from this app');
  String get scanInvalid => _t('这不是本应用的链接', 'This is not a link from this app');
  String openTitle(String name) => _t('前往$name？', 'Go to $name?');
  String openHint(String current) => _t(
    '该内容属于另一所学校。切换后将以该校的登录状态打开，不会携带$current的身份。',
    'This content belongs to another school. It opens with your sign-in there and never uses your identity at $current.',
  );
  String get open => _t('切换并打开', 'Switch and open');
  String get stay => _t('留在当前学校', 'Stay here');
  String get unsupported => _t(
    '当前版本不支持打开此链接，请升级应用后重试。',
    'This version cannot open the link. Please update the app and try again.',
  );
  String get checkUpdate => _t('检查更新', 'Check for updates');
  String get upToDate => _t('没有可用的更新', 'No update available');

  String joinTitle(String name) => _t('加入$name', 'Join $name');
  String joinPolicy(String? policy) => switch (policy) {
    'Open' => _t(
      '账号已验证，确认后即可加入。',
      'Your account is verified. Confirm to join.',
    ),
    'InviteOrReview' => _t(
      '填写有效邀请码可直接加入。没有邀请码时，可提交申请，由本校管理员审核。',
      'Enter an invitation code to join immediately, or apply for school admin approval.',
    ),
    'Invite' => _t(
      '该校仅限受邀用户加入，请填写有效邀请码。',
      'You need an invitation code to join.',
    ),
    'VerifiedDomain' => _t(
      '请使用该校认可的校园邮箱加入。',
      'Use an approved campus email to join.',
    ),
    'CampusSSO' => _t('请使用该校的统一身份认证加入。', 'Use the campus sign-on to join.'),
    _ => _t('该校暂不接受新成员加入。', 'This school is not accepting new members.'),
  };
  String get applicationReason => _t('申请说明（选填）', 'Reason (optional)');
  String get applyJoin => _t('提交入校申请', 'Apply to join');
  String get checkReview => _t('查看审核结果', 'Check application status');
  String get pendingReview => _t(
    '申请已提交，正在等待本校管理员审核。通过后可重新登录。',
    'Your application is pending review. Sign in again after approval.',
  );
  String get rejectedReview => _t(
    '申请未通过。你仍可凭有效邀请码加入。',
    'Your application was declined. You can still join with a valid invitation code.',
  );
  String get inviteCode => _t('邀请码', 'Invitation code');
  String get join => _t('确认加入', 'Join');
  String get oneSchool => _t(
    '一个账号同一时间只能属于一所学校。',
    'An account can belong to only one school at a time.',
  );
  String get boundTitle =>
      _t('你已加入其他学校', 'You already belong to another school');
  String boundHint(String name) => _t(
    '该账号当前属于$name。如需加入本校，请先申请转校。',
    'This account belongs to $name. Request a transfer to join this school.',
  );
  String goTo(String name) => _t('前往$name', 'Go to $name');

  String get account => _t('账号中心', 'Account');
  String get accountHint => _t('转校、离校与申诉', 'Transfers, leaving and appeals');
  String get accountLoginHint => _t(
    '学校暂停或成员被冻结时，也可在此验证账号后申诉或转校。',
    'Verify your account to appeal or transfer, even while the school or your membership is suspended.',
  );
  String get noSchool => _t('尚未加入学校', 'You have not joined a school');
  String memberStatus(String? status) => switch (status) {
    'Active' => _t('正常', 'Active'),
    'Suspended' => _t('已冻结', 'Suspended'),
    _ => _t('已离校', 'Left'),
  };
  String get transfer => _t('转校', 'Transfer');
  String get transferHint => _t(
    '获批前仍保留原学校；获批后需要重新登录，原有内容留在原校。',
    'You keep your school until approval. Afterwards you sign in again and existing content stays behind.',
  );
  String get targetSchool => _t('目标学校', 'Target school');
  String get reason => _t('原因', 'Reason');
  String get reasonPlaceholder => _t(
    '请输入转校、离校或申诉原因',
    'Enter a reason for transferring, leaving, or appealing',
  );
  String get reasonRequired => _t('请先填写原因', 'Please enter a reason first');
  String get onlyOneSchoolHint => _t(
    '当前仅有一所学校，暂不支持转校或离开学校。',
    'Only one school is available right now, so transferring or leaving is unavailable.',
  );
  String get applyTransfer => _t('申请转校', 'Request transfer');
  String get cancelTransfer => _t('取消申请', 'Cancel request');
  String transferStatus(String status) => switch (status) {
    'Pending' => _t('待处理', 'Pending'),
    'Approved' => _t('已批准', 'Approved'),
    'Rejected' => _t('已拒绝', 'Rejected'),
    'Cancelled' => _t('已取消', 'Cancelled'),
    _ => _t('已过期', 'Expired'),
  };
  String get leave => _t('离开学校', 'Leave school');
  String get leaveHint => _t(
    '离开后立即退出登录，已发布的内容保留。',
    'You are signed out at once. Published content remains.',
  );
  String get appeal => _t('申诉冻结', 'Appeal suspension');
  String get appealSent => _t('申诉已提交', 'Appeal submitted');
  String get cancel => _t('取消', 'Cancel');
  String get confirm => _t('确认', 'Confirm');
  String get resetPasswordHint => _t(
    '将退出登录，并通过验证码重置密码。',
    'You will be signed out and reset the password with a code.',
  );
  String get postPending =>
      _t('已提交，审核通过后公开', 'Submitted. It will be public after review.');
  String get feedbackSchool => _t('反馈将标注学校：', 'Feedback is labelled with: ');
  String get changeContact => _t('更换联系方式', 'Change contact');
  String get changeContactDesc =>
      _t('修改登录邮箱或手机号', 'Update your login email or phone');
  String get newContactPlaceholder =>
      _t('新的邮箱或手机号', 'New email or phone number');
  String get contactChanged => _t('联系方式已更新', 'Contact updated');
}
