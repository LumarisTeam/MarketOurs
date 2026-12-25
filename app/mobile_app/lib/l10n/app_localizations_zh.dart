// ignore: unused_import
import 'package:intl/intl.dart' as intl;

import 'app_localizations.dart';

// ignore_for_file: type=lint

/// The translations for Chinese (`zh`).
class AppLocalizationsZh extends AppLocalizations {
  AppLocalizationsZh([String locale = 'zh']) : super(locale);

  @override
  String get toggleSidebar => '切换侧边栏';

  @override
  String get appTitle => '光汇';

  @override
  String get appSlogan => '校园集市';

  @override
  String get followSystem => '跟随系统';

  @override
  String get cancel => '取消';

  @override
  String get ok => '确定';

  @override
  String get confirm => '确认';

  @override
  String get retry => '重试';

  @override
  String get reload => '重新加载';

  @override
  String get save => '保存';

  @override
  String get delete => '删除';

  @override
  String get edit => '编辑';

  @override
  String get search => '搜索';

  @override
  String get submit => '提交';

  @override
  String get back => '返回';

  @override
  String get close => '关闭';

  @override
  String get done => '完成';

  @override
  String get next => '下一步';

  @override
  String get yes => '是';

  @override
  String get no => '否';

  @override
  String get themeLight => '亮色';

  @override
  String get themeDark => '暗色';

  @override
  String get themeSystem => '跟随系统';

  @override
  String get themeMode => '主题模式';

  @override
  String get themeSubtitle => '切换浅色、深色或跟随系统';

  @override
  String get themeHint => '点击切换显示模式';

  @override
  String get appearanceModeTitle => '选择外观模式';

  @override
  String get tabHome => '首页';

  @override
  String get tabHot => '热榜';

  @override
  String get homeTabLatest => '最新';

  @override
  String get tabNotifications => '通知';

  @override
  String get tabProfile => '我的';

  @override
  String get tabTeacherComments => '课程';

  @override
  String get teacherCommentsTitle => '课程评价';

  @override
  String get teacherCommentsSubtitle => '搜索教师或课程查看评价，也可以提交自己的课程体验。';

  @override
  String get teacherCommentsSearchPlaceholder => '搜索教师或课程';

  @override
  String get teacherCommentsSearch => '搜索';

  @override
  String get teacherCommentsEmptyTeacher => '尚未选择';

  @override
  String get teacherCommentsCurrentTeacher => '教师';

  @override
  String get teacherCommentsAverageStar => '评分';

  @override
  String get teacherCommentsTotalCount => '评价';

  @override
  String get teacherCommentsApprovedComments => '已通过评价';

  @override
  String get teacherCommentsSearchFirst => '搜索教师或课程来查看评价。';

  @override
  String get teacherCommentsNoApprovedComments => '暂时没有已通过的评价。';

  @override
  String get teacherCommentsEmptyList => '暂无已通过的教师课程评价。';

  @override
  String get teacherCommentsCreateTitle => '提交评价';

  @override
  String get teacherCommentsCreateSubtitle => '提交后会进入 AI 审核，通过后公开展示。';

  @override
  String get teacherCommentsLoginRequired => '登录后提交评价';

  @override
  String get teacherCommentsTeacherPlaceholder => '教师姓名';

  @override
  String get teacherCommentsCoursePlaceholder => '课程名称';

  @override
  String get teacherCommentsStarLabel => '评分';

  @override
  String get teacherCommentsCommentPlaceholder => '课程体验、授课方式、作业节奏等...';

  @override
  String get teacherCommentsSubmit => '提交评价';

  @override
  String get teacherCommentsSubmitted => '评价已提交，等待审核通过后展示';

  @override
  String get teacherCommentsTeacherRequired => '请输入教师姓名';

  @override
  String get teacherCommentsCourseRequired => '请输入课程名称';

  @override
  String teacherCommentsCommentTooLong(int max) {
    return '评价内容不能超过 $max 字';
  }

  @override
  String get teacherCommentsNoComment => '该评价没有填写文字内容。';

  @override
  String get teacherCommentsBrowse => '浏览评价';

  @override
  String get teacherCommentsMyComments => '我的评价';

  @override
  String get teacherCommentsMineEmpty => '你还没有提交过评价。';

  @override
  String get teacherCommentsMineLoadError => '我的评价加载失败，请稍后重试。';

  @override
  String get teacherCommentsEdit => '编辑';

  @override
  String get teacherCommentsDelete => '删除';

  @override
  String get teacherCommentsEditTitle => '修改评价';

  @override
  String get teacherCommentsEditSubtitle => '修改后需重新审核，审核通过后公开展示。';

  @override
  String get teacherCommentsSave => '保存';

  @override
  String get teacherCommentsUpdated => '评价已更新，重新进入审核';

  @override
  String get teacherCommentsDeleted => '评价已删除';

  @override
  String get teacherCommentsDeleteTitle => '删除评价';

  @override
  String get teacherCommentsDeleteDescription => '此操作不可撤销。确定要删除这条评价吗？';

  @override
  String get teacherCommentsStatusApproved => '已通过';

  @override
  String get teacherCommentsStatusPending => '审核中';

  @override
  String get authLogin => '登录';

  @override
  String get authRegister => '注册账号';

  @override
  String get authForgotPassword => '找回密码';

  @override
  String get authResetPassword => '重置密码';

  @override
  String get authChangePassword => '修改密码';

  @override
  String get authLogout => '退出登录';

  @override
  String get authLogoutDesc => '清除当前会话';

  @override
  String get authAccount => '账号';

  @override
  String get authPassword => '密码';

  @override
  String get authVerificationCode => '验证码';

  @override
  String get authSendCode => '发送验证码';

  @override
  String get authAccountPlaceholder => '账号 / 邮箱 / 手机号';

  @override
  String get authPasswordPlaceholder => '请输入密码';

  @override
  String get authCodePlaceholder => '6 位验证码';

  @override
  String get authNamePlaceholder => '给自己起个名字';

  @override
  String get authAccountHint => '邮箱或手机号';

  @override
  String get authNewPassword => '新密码';

  @override
  String get authOldPassword => '当前密码';

  @override
  String get authConfirmPassword => '确认密码';

  @override
  String get authPasswordRequirement => '至少6位，含大写、小写字母和数字';

  @override
  String get authCodeLogin => '验证码登录';

  @override
  String get authPasswordLogin => '密码登录';

  @override
  String get authAlreadyHaveAccount => '已有账号？返回登录';

  @override
  String get authNoAccount => '还没有账号？去注册';

  @override
  String get authForgotPasswordPrompt => '忘记密码？';

  @override
  String get authSendCodeSuccess => '验证码已发送';

  @override
  String get authSendCodeFailed => '发送验证码失败，请稍后重试';

  @override
  String get authLoginSuccess => '登录成功';

  @override
  String get authLoginFailed => '登录失败，请稍后重试';

  @override
  String get authRegisterSuccess => '注册成功';

  @override
  String get authRegisterFailed => '注册失败，请稍后重试';

  @override
  String get authResetFailed => '重置密码失败，请稍后重试';

  @override
  String get authChangePasswordFailed => '修改密码失败，请稍后重试';

  @override
  String get authVerifyFailed => '验证失败，请稍后重试';

  @override
  String get authUsernameOrPasswordWrong => '用户名或密码错误';

  @override
  String get authRegisterVerifyTitle => '验证注册';

  @override
  String get authRegisterVerifyHint => '请输入发送到您账号的验证码';

  @override
  String get authSelectAvatar => '选择头像';

  @override
  String get authRandomAvatar => '随机生成';

  @override
  String get authPickFromGallery => '从相册选择';

  @override
  String get authTakePhoto => '拍照';

  @override
  String get authResendCode => '重新发送';

  @override
  String get profileInfo => '资料信息';

  @override
  String get profileSecurity => '账户安全';

  @override
  String get profileSocial => '社交管理';

  @override
  String get profileBindings => '第三方绑定';

  @override
  String get profileNickname => '昵称';

  @override
  String get profileBio => '简介';

  @override
  String get profileEmail => '邮箱';

  @override
  String get profilePhone => '手机';

  @override
  String get profileEmailVerified => '已通过安全验证';

  @override
  String get profileEmailNotVerified => '尚未进行安全验证';

  @override
  String get profileVerifyEmail => '去验证';

  @override
  String get profileVerifyEmailTitle => '邮箱验证';

  @override
  String get profileEnterCode => '输入验证码';

  @override
  String get profileEnterCodeHint => '请输入收到的验证码';

  @override
  String get profileConfirmVerify => '确认验证';

  @override
  String get profileNotLoggedIn => '还没有登录';

  @override
  String get profileNotLoggedInDesc => '登录后可以查看个人资料、管理安全设置。';

  @override
  String get profileGoLogin => '去登录';

  @override
  String get profileEditProfile => '编辑资料';

  @override
  String get profileSaveChanges => '保存修改';

  @override
  String get profileSaving => '保存中...';

  @override
  String get profileUpdated => '个人资料已更新';

  @override
  String get profileUpdateFailed => '保存失败，请稍后重试';

  @override
  String get profileNoNickname => '未设置昵称';

  @override
  String get profileNoBio => '还没有写简介';

  @override
  String get profileNoEmail => '未绑定';

  @override
  String get profileClickToChangeAvatar => '点击更换头像';

  @override
  String get profileChangePasswordTitle => '修改密码';

  @override
  String get profileChangePasswordDesc => '更新当前账号密码';

  @override
  String get profileFollowBlock => '关注与屏蔽';

  @override
  String get profileFollowBlockDesc => '管理关注的用户和屏蔽列表';

  @override
  String get profileAbout => '关于';

  @override
  String get profileTerms => '用户协议';

  @override
  String get profileTermsDesc => '查看平台使用条款';

  @override
  String get profilePrivacy => '隐私条款';

  @override
  String get profilePrivacyDesc => '了解我们如何保护你的信息';

  @override
  String get legalOpenInBrowser => '在浏览器中打开';

  @override
  String get profileDisplaySettings => '显示设置';

  @override
  String get profileManageSocialDesc => '管理 Github、Google 等平台关联';

  @override
  String get profileNavTitle => '我的';

  @override
  String get profilePublicProfile => '用户主页';

  @override
  String get profileUnknownDate => '未知';

  @override
  String get profileEmailVerifySuccess => '邮箱验证成功';

  @override
  String get profileSubmitting => '提交中...';

  @override
  String get profileLogoutDesc => '清除当前会话';

  @override
  String get profileFollowers => '粉丝';

  @override
  String get profileFollowing => '关注';

  @override
  String get profileFollow => '关注';

  @override
  String get profileUnfollow => '已关注';

  @override
  String get profileBlock => '屏蔽';

  @override
  String get profileUnblock => '已屏蔽';

  @override
  String get profileThisIsYou => '这是你';

  @override
  String get profileManageMyProfile => '管理我的资料';

  @override
  String get profileJoinDate => '加入时间';

  @override
  String get profileOwnerLowkey => '这个人很低调，还没有写简介。';

  @override
  String get profileRecentPosts => '最近发布';

  @override
  String get profileRecentPostsSubtitle => '看看这位同学最近在 光汇 分享了什么。';

  @override
  String get profileNoPublicPosts => '还没有公开帖子';

  @override
  String get profileNoFollows => '还没有关注任何人';

  @override
  String get profileReachedEnd => '已经到底了';

  @override
  String get postCreate => '发布帖子';

  @override
  String get postCreatePublishing => '发布中...';

  @override
  String get postCreatePublish => '发布';

  @override
  String get postCreateTitle => '帖子标题';

  @override
  String get postCreateTitleEmpty => '请输入标题';

  @override
  String postCreateTitleTooLong(int max) {
    return '标题长度不能超过 $max 位';
  }

  @override
  String get postCreateContent => '分享此刻的新鲜事...';

  @override
  String get postCreateContentEmpty => '请输入内容或添加图片';

  @override
  String postCreateContentTooLong(int max) {
    return '内容长度不能超过 $max 位';
  }

  @override
  String get postCreateImages => '图片';

  @override
  String get postCreateAddImages => '添加图片';

  @override
  String get postCreateNoImages => '还没选择图片';

  @override
  String get postCreateTag => '标签';

  @override
  String get postCreateNoTag => '无标签';

  @override
  String get postCreated => '帖子已发布';

  @override
  String get postCreateFailed => '帖子创建失败';

  @override
  String get postUploading => '上传中...';

  @override
  String get postImagesUploadFailed => '图片上传失败';

  @override
  String get postDetail => '详情';

  @override
  String get postDetailTitle => '帖子详情';

  @override
  String get postNotFound => '帖子不存在';

  @override
  String get postDeleted => '帖子已删除';

  @override
  String get postDeleteConfirm => '确认删除此帖子？';

  @override
  String get postEdit => '编辑帖子';

  @override
  String get postNoComments => '暂无评论';

  @override
  String get postWriteComment => '写下你的评论...';

  @override
  String get postCommentSent => '评论已发布';

  @override
  String get postCommentFailed => '评论发送失败';

  @override
  String get postShareTitle => '来自光汇的帖子';

  @override
  String postShareText(String name, String title) {
    return '来自 $name 的帖子: $title';
  }

  @override
  String get postCommentSortNewest => '最新';

  @override
  String get postCommentSortOldest => '最早';

  @override
  String get postCommentSortHot => '最热';

  @override
  String get postLoadMore => '加载更多';

  @override
  String get postLoading => '加载中...';

  @override
  String get postUserNotFound => '用户不存在';

  @override
  String get postPleaseLogin => '请先登录';

  @override
  String get postImageSaveSuccess => '图片已保存到系统相册';

  @override
  String get postImageSaveFailed => '图片保存失败';

  @override
  String get postTagTitle => '标签';

  @override
  String get postTagEmpty => '这个标签下还没有帖子';

  @override
  String get homeSearchPlaceholder => '搜索帖子、话题或用户';

  @override
  String get homeEmpty => '还没有帖子';

  @override
  String get homeHotEmpty => '还没有热门帖子';

  @override
  String get notificationTitle => '通知';

  @override
  String get notificationEmpty => '暂时没有通知';

  @override
  String get notificationPushSettings => '推送设置';

  @override
  String get notificationEmail => '邮件通知';

  @override
  String get notificationEmailDesc => '当收到新回复或系统通知时发送邮件';

  @override
  String get notificationCommentPush => '评论回复推送';

  @override
  String get notificationCommentPushDesc => '当有人回复您的贴子或评论时推送';

  @override
  String get notificationHotListPush => '每日热榜推送';

  @override
  String get notificationHotListPushDesc => '每天早晨接收校园最热贴子精选';

  @override
  String get notificationSaving => '保存中...';

  @override
  String get notificationSaveSettings => '保存设置';

  @override
  String get notificationSaved => '保存成功';

  @override
  String get notificationSaveFailed => '保存失败';

  @override
  String get notificationTypeCommentReplyTitle => '回复提醒';

  @override
  String notificationTypeCommentReplyContent(
    String commenterName,
    String bodySnippet,
  ) {
    return '$commenterName 回复了你: $bodySnippet';
  }

  @override
  String get notificationTypePostReplyTitle => '新评论';

  @override
  String notificationTypePostReplyContent(
    String commenterName,
    String bodySnippet,
  ) {
    return '$commenterName 评论了你的帖子: $bodySnippet';
  }

  @override
  String get notificationTypeHotListTitle => '🔥 今日校园热榜';

  @override
  String get notificationTypeHotListHeader => '来看看大家都在聊什么：';

  @override
  String get notificationTypeReviewTitle => '审核信息';

  @override
  String get notificationTypeReviewEntityPost => '帖子';

  @override
  String get notificationTypeReviewEntityComment => '评论';

  @override
  String get notificationTypeReviewEntityTeacherComment => '教师评价';

  @override
  String notificationTypeReviewApproved(String entity, String name) {
    return '您的$entity \'$name\' 已通过审核';
  }

  @override
  String notificationTypeReviewRejected(
    String entity,
    String name,
    String reason,
  ) {
    return '您的$entity \'$name\' 未通过审核: $reason';
  }

  @override
  String get notificationTypeSystemTitle => '系统通知';

  @override
  String get hotRank => '热榜';

  @override
  String hotWatch(int count) {
    return '$count 热度';
  }

  @override
  String get likePost => '点赞';

  @override
  String get dislikePost => '点踩';

  @override
  String get verified => '已验证';

  @override
  String get unverified => '未验证';

  @override
  String get dateJustNow => '刚刚';

  @override
  String dateMinutesAgo(int minutes) {
    return '$minutes分钟前';
  }

  @override
  String dateHoursAgo(int hours) {
    return '$hours小时前';
  }

  @override
  String dateDaysAgo(int days) {
    return '$days天前';
  }

  @override
  String get dateYesterday => '昨天';

  @override
  String get privacyPolicy => '隐私政策';

  @override
  String get termsOfService => '服务条款';

  @override
  String get settingsTitle => '设置';

  @override
  String get settingsLanguage => '语言';

  @override
  String get settingsLanguageTitle => '语言设置';

  @override
  String successUploadImages(int count) {
    return '成功上传 $count 张图片';
  }

  @override
  String get errorGeneral => '操作失败，请稍后重试';

  @override
  String get errorNetworkTimeout => '连接服务器超时';

  @override
  String get errorNetworkFailed => '网络连接失败';

  @override
  String get errorRequestCancelled => '请求已取消';

  @override
  String get errorFileUnsupported => '不支持的文件类型，仅限图片 (jpg, png, gif, webp)';

  @override
  String get errorFileNotFound => '文件未找到';

  @override
  String get errorFileUploadFailed => '文件上传失败';

  @override
  String get errorAvatarUploadFailed => '头像上传失败';

  @override
  String get errorServerError => '服务器错误，请稍后重试';

  @override
  String get errorMessage_k1001 => '请求参数格式错误';

  @override
  String get errorMessage_k2001 => '用户不存在';

  @override
  String get errorMessage_k2002 => '账号已存在';

  @override
  String get errorMessage_k2003 => '用户不存在或密码错误';

  @override
  String get errorMessage_k2004 => '账号尚未激活或已被禁用';

  @override
  String get errorMessage_k3001 => '验证码无效或已过期';

  @override
  String get errorMessage_k3002 => '注册信息已过期';

  @override
  String get errorMessage_k3003 => '验证码无效或已过期';

  @override
  String get errorMessage_k4001 => '权限不足';

  @override
  String get errorMessage_k4002 => '令牌无效或已过期';

  @override
  String get errorMessage_k5001 => '帖子不存在';

  @override
  String get errorMessage_k5002 => '评论不存在';

  @override
  String get errorMessage_k6001 => '操作失败';

  @override
  String get errorMessage_k6002 => '缓存操作失败';

  @override
  String get errorMessage_k6003 => '外部服务调用失败';

  @override
  String get errorMessage_k7001 => '关注失败';

  @override
  String get errorMessage_k7002 => '取消关注失败';

  @override
  String get errorMessage_k7003 => '屏蔽失败';

  @override
  String get errorMessage_k7004 => '取消屏蔽失败';

  @override
  String get errorMessage_k8001 => '不支持的文件类型';

  @override
  String get errorMessage_k8002 => '文件大小超限';

  @override
  String get errorMessage_k9001 => '敏感词检测未通过';

  @override
  String get errorMessage_k10001 => 'OAuth 提供商不支持';

  @override
  String get oauthGithub => 'GitHub';

  @override
  String get oauthGoogle => 'Google';

  @override
  String get oauthWeixin => '微信';

  @override
  String get oauthOurs => '校园账号';

  @override
  String get oauthOtherMethods => '其他方式登录';

  @override
  String get oauthBindTitle => '绑定第三方账号';

  @override
  String get oauthBindSuccess => '绑定成功';

  @override
  String get oauthBindFailed => '绑定失败';

  @override
  String get oauthUnbind => '解绑';

  @override
  String get oauthUnbindConfirm => '确认解绑此第三方账号？';

  @override
  String get oauthGoBind => '去绑定';

  @override
  String get oauthNotBound => '未绑定';

  @override
  String get language_en => 'English';

  @override
  String get language_zh => '简体中文';

  @override
  String get language_zh_Hant => '繁體中文';

  @override
  String get language_ja => '日本語';

  @override
  String get language_ru => 'Русский';

  @override
  String get language_fr => 'Français';

  @override
  String get language_de => 'Deutsch';

  @override
  String get language_ko => '한국어';

  @override
  String get validatorAccountRequired => '请输入账号';

  @override
  String get validatorPasswordRequired => '请输入密码';

  @override
  String get validatorCodeRequired => '请输入验证码';

  @override
  String get validatorNameRequired => '请输入显示名称';

  @override
  String validatorNameTooLong(int max) {
    return '用户名长度不能超过 $max 位';
  }

  @override
  String get validatorConfirmPasswordMismatch => '两次输入的密码不一致';

  @override
  String get validatorPasswordWeak => '至少6位，含大写、小写字母和数字';

  @override
  String get validatorEmailInvalid => '请输入有效的邮箱地址';

  @override
  String get oauthWebViewCantReceive => '无法接收登录回调，请重试';

  @override
  String get oauthWebViewCantOpenBrowser => '无法打开系统浏览器，请检查系统设置';

  @override
  String get oauthWebViewCantInitiate => '无法发起第三方认证，请稍后重试';

  @override
  String get oauthWebViewLoginFailed => '登录失败，缺少令牌';

  @override
  String get oauthWebViewOpenBrowser => '正在打开系统浏览器';

  @override
  String get oauthWebViewAuthorizeInBrowser => '请在浏览器中完成授权';

  @override
  String get oauthWebViewAutoReturn => '完成后会自动回到光汇';

  @override
  String get oauthWebViewOpening => '正在打开';

  @override
  String get oauthWebViewReopen => '重新打开';

  @override
  String oauthBindProvider(String provider) {
    return '绑定 $provider';
  }

  @override
  String oauthLoginProvider(String provider) {
    return '$provider 登录';
  }

  @override
  String get verifyCodeSentContinue => '验证码已发送，请继续重置密码';

  @override
  String get loginFailedCheckAccount => '登录失败，请检查账号和密码';

  @override
  String get loginFailedCheckCode => '登录失败，请检查验证码';

  @override
  String get displayName => '显示名称';

  @override
  String get uploadingImages => '正在上传图片';

  @override
  String postWatchCount(int count) {
    return '$count 次浏览';
  }

  @override
  String get commentBindingSuccess => '绑定成功';

  @override
  String get commentBindingSuccessRefreshFailed => '绑定成功，但刷新资料失败，请稍后下拉刷新';

  @override
  String get postEditTitle => '编辑帖子';

  @override
  String get postDeleteTitle => '删除帖子';

  @override
  String get postSelectTag => '选择标签';

  @override
  String get postTagAdminPreset => '标签由管理员预设，可不选择。';

  @override
  String get postEmptyCommentCTA => '分享你的见解，成为第一个评论的人。';

  @override
  String postCommentCount(int count) {
    return '评论 $count';
  }

  @override
  String get passwordResetSuccess => '密码已重置，请重新登录';

  @override
  String get registerComplete => '注册完成，请使用账号密码登录';

  @override
  String get goBack => '返回上一步';

  @override
  String codeSentToAccount(String account) {
    return '验证码已发送至 $account';
  }

  @override
  String get codeMinLength => '验证码至少4位';

  @override
  String get regenerateInstructions => '重新获取重置说明';

  @override
  String get passwordNewPlaceholder => '新密码';

  @override
  String get passwordRequirementHint => '密码，至少6位，含大小写字母和数字';

  @override
  String get authAgreeToTermsPrefix => '我已阅读并同意';

  @override
  String get authAnd => '和';

  @override
  String get authMustAgreeTerms => '请先阅读并同意用户协议和隐私条款';

  @override
  String get noTagAvailable => '当前没有可进入的标签';

  @override
  String get enterTagPage => '进入标签页';

  @override
  String get chooseTagHint => '选择一个标签，查看该标签下的帖子。';

  @override
  String get unnamedTag => '未命名标签';

  @override
  String get waitFirstPoster => '等第一位同学来发布内容，或者稍后再刷新看看。';

  @override
  String get tryDifferentKeyword => '换个关键词试试，或者清空搜索回到首页。';

  @override
  String get refreshingPosts => '正在刷新帖子...';

  @override
  String get searching => '正在搜索...';

  @override
  String get loadingFailed => '加载失败';

  @override
  String get hotListEmpty => '热榜暂时为空';

  @override
  String get hotListEmptyDesc => '等大家再热闹一点，热门帖子就会出现在这里。';

  @override
  String get validatorCodeRequiredToken => '请输入验证码或 Token';

  @override
  String validatorAccountTooLong(int max) {
    return '账号长度不能超过 $max 位';
  }

  @override
  String get validatorEmailOrPhoneRequired => '请输入有效的邮箱或手机号';

  @override
  String get validatorPasswordMinLength => '密码至少 6 位';

  @override
  String get reply => '回复';

  @override
  String get editPostAction => '编辑';

  @override
  String get deletePostAction => '删除';

  @override
  String get share => '分享';

  @override
  String get myProfile => '我的主页';

  @override
  String get nextExit => '再按一次退出应用';

  @override
  String get anonymousUser => '匿名用户';

  @override
  String get postUnnamed => '未命名帖子';

  @override
  String get postNoContent => '这个帖子还没有填写内容。';

  @override
  String get postNoContentDesc => '这个帖子还没有内容描述。';

  @override
  String get postNoDescription => '这个帖子还没有填写描述。';

  @override
  String get postDetailNotFound => '帖子详情不存在';

  @override
  String get postDataEmpty => '帖子数据为空';

  @override
  String postCommentTooLong(int max) {
    return '评论内容长度不能超过 $max 位';
  }

  @override
  String get postUpdated => '帖子已更新';

  @override
  String get replyComment => '回复评论';

  @override
  String get replyHint => '输入回复内容';

  @override
  String get replySent => '回复已发送';

  @override
  String get editCommentTitle => '编辑评论';

  @override
  String get editCommentHint => '更新评论内容';

  @override
  String get commentUpdated => '评论已更新';

  @override
  String get commentDeleteConfirm => '确定删除这条评论吗？';

  @override
  String get commentDeleted => '评论已删除';

  @override
  String get shareFailed => '分享失败，请稍后重试';

  @override
  String get shareImageFailed => '转发图片失败，请稍后重试';

  @override
  String get noPhotoPermission => '没有相册权限，无法保存图片';

  @override
  String get imageSaveFailed => '保存图片失败，请稍后重试';

  @override
  String get imageActions => '图片操作';

  @override
  String imageCurrentPosition(int current, int total) {
    return '当前图片：$current / $total';
  }

  @override
  String get saveImageAction => '保存图片';

  @override
  String get forwardImage => '转发图片';

  @override
  String get forwardImageTitle => '转发图片';

  @override
  String blockConfirmMessage(String name) {
    return '确定要屏蔽 $name 吗？屏蔽后你将看不到对方的帖子。';
  }

  @override
  String get blockSuccess => '已屏蔽该用户';

  @override
  String get tagUnavailableTitle => '标签暂不可用';

  @override
  String get tagNotFoundDesc => '没有找到这个标签。';

  @override
  String get tagGoHome => '返回首页';

  @override
  String get tagSearchPlaceholder => '在该标签下搜索帖子';

  @override
  String get tagNoPostsDesc => '等同学们发布更多内容后，这里会出现帖子。';

  @override
  String get tagNoSearchResultsDesc => '换个关键词试试。';

  @override
  String get tagRefreshingPosts => '正在刷新帖子...';

  @override
  String get tagSearching => '正在搜索...';

  @override
  String get homeNoSearchResults => '没有找到相关帖子';

  @override
  String get captchaFailed => '获取验证失败，请重试';

  @override
  String get captchaVerifyFailed => '验证失败，请重试';

  @override
  String get captchaComplete => '请完成验证';

  @override
  String get captchaDragSlider => '拖动滑块使拼图对齐';

  @override
  String get captchaDragComplete => '拖动滑块完成拼图';

  @override
  String get captchaRefreshLabel => '刷新';

  @override
  String get passwordChanged => '密码修改成功';

  @override
  String get currentPasswordPlaceholder => '当前密码';

  @override
  String get enterCurrentPassword => '请输入当前密码';

  @override
  String get newPasswordPlaceholder => '新密码，至少 6 位';

  @override
  String get enterNewPassword => '请输入新密码';

  @override
  String passwordMinLength(int min) {
    return '密码至少 $min 位';
  }

  @override
  String passwordMaxLength(int max) {
    return '密码长度不能超过 $max 位';
  }

  @override
  String get confirmPasswordPlaceholder => '确认新密码';

  @override
  String get passwordsMismatch => '两次输入的密码不一致';

  @override
  String get profileBioPlaceholder => '个人简介';

  @override
  String profileBioTooLong(int max) {
    return '个人简介长度不能超过 $max 位';
  }

  @override
  String get profileNotSet => '未设置';

  @override
  String get profileConfirmLogout => '确认退出登录？';

  @override
  String get profileConfirmLogoutDesc => '退出登录将清除当前会话，可能需要重新登录。';

  @override
  String get profileUnfollowLabel => '取消关注';

  @override
  String get profileUnblockLabel => '取消屏蔽';

  @override
  String get profileFollowingEmptyDesc => '去发现感兴趣的用户并关注他们吧';

  @override
  String get profileBlockListEmptyDesc => '你的屏蔽列表是空的';

  @override
  String get profileLoadFailed => '个人资料加载失败';

  @override
  String get userInfoLoadFailed => '用户信息加载失败';

  @override
  String get bindingTitle => '第三方绑定';

  @override
  String get bindingSubtitle => '将您的账号与第三方平台关联，方便快速登录';

  @override
  String get bindingFirstWarning => '请先绑定邮箱或手机号后再解绑';

  @override
  String bindingUnbindCheckTitle(String provider) {
    return '解绑 $provider';
  }

  @override
  String get bindingUnbindCheckDesc => '解绑前需要完成本次邮箱或手机验证码校验。';

  @override
  String get bindingContinue => '继续';

  @override
  String bindingUnboundSuccess(String provider) {
    return '$provider 已解绑';
  }

  @override
  String get bindingBound => '已绑定';

  @override
  String get bindingUnbind => '解绑';

  @override
  String get bindingGoBind => '去绑定';

  @override
  String get bindingEmailTab => '邮箱';

  @override
  String get bindingPhoneTab => '手机';

  @override
  String get bindingCodeSent => '验证码已发送';

  @override
  String get bindingEnterCode => '请输入验证码';

  @override
  String bindingUnbindTitle(String provider) {
    return '解绑 $provider';
  }

  @override
  String get bindingUnbindDesc => '选择邮箱或手机接收验证码，验证通过后立即解绑。';

  @override
  String get bindingSendCode => '发送';

  @override
  String get bindingSending => '发送中';

  @override
  String get bindingConfirmUnbind => '确认解绑';

  @override
  String get bindingUnbinding => '解绑中...';

  @override
  String codeResendAfterSeconds(int seconds) {
    return '${seconds}s 后重新发送';
  }

  @override
  String get pushNotificationChannelName => '光汇 通知';

  @override
  String get pushNotificationChannelDesc => '用于评论回复、热门动态与系统提醒';

  @override
  String get pushTokenUpdateFailed => '推送 Token 更新失败';

  @override
  String get serviceErrorFollow => '关注服务响应格式异常';

  @override
  String get serviceErrorNotification => '通知响应格式异常';

  @override
  String get serviceErrorComment => '评论列表响应格式异常';

  @override
  String get serviceErrorUser => '用户服务响应格式异常';

  @override
  String get serviceErrorPost => '帖子列表响应格式异常';

  @override
  String get detailLoadFailed => '详情加载失败';

  @override
  String get tokenRefreshIncomplete => '令牌刷新失败：服务端返回了不完整的令牌数据';

  @override
  String get changeActionLabel => '更改';

  @override
  String get editedLabel => '已编辑';

  @override
  String lastUpdatedLabel(String date) {
    return '最后更新：$date';
  }

  @override
  String get feedbackTitle => '意见反馈';

  @override
  String get feedbackSubtitle => '提交问题或建议，帮助我们改进';

  @override
  String get feedbackContentLabel => '问题描述';

  @override
  String get feedbackContentPlaceholder => '请描述你遇到的问题';

  @override
  String get feedbackContentRequired => '请填写问题描述';

  @override
  String get feedbackContactLabel => '联系方式';

  @override
  String get feedbackContactPlaceholder => '手机号 / 邮箱 / QQ 等';

  @override
  String get feedbackContactRequired => '请填写联系方式';

  @override
  String get feedbackImagesLabel => '图片（选填，最多 6 张）';

  @override
  String get feedbackAddImage => '添加图片';

  @override
  String get feedbackSubmitting => '提交中…';

  @override
  String get feedbackSubmitSuccess => '反馈已提交，感谢你的支持！';

  @override
  String get feedbackPickImageFailed => '选择图片失败，请重试';

  @override
  String get feedbackImageTooMany => '最多上传 6 张图片';

  @override
  String get profileAppSettings => '应用设置';

  @override
  String get permissionSettingsTitle => '权限管理';

  @override
  String get permissionSettingsEntryDesc => '查看应用申请的系统权限';

  @override
  String get permissionSettingsIntro =>
      '光汇只会在使用相关功能时申请系统权限。不同系统展示的权限可能不同，你可以在这里查看状态，或前往系统设置随时调整。';

  @override
  String get permissionSectionTitle => '系统权限';

  @override
  String permissionSummary(int granted, int total) {
    return '已开启 $granted / $total 项';
  }

  @override
  String get permissionNotificationsTitle => '通知';

  @override
  String get permissionNotificationsDesc => '接收评论回复、热榜提醒和系统消息';

  @override
  String get permissionCameraTitle => '相机';

  @override
  String get permissionCameraDesc => '拍摄头像和帖子图片';

  @override
  String get permissionCameraNeeded => '相机权限未开启，请前往系统设置开启';

  @override
  String get permissionPhotosTitle => '照片';

  @override
  String get permissionPhotosDesc => '从相册选择图片，或将帖子图片保存到相册';

  @override
  String get permissionStatusGranted => '已开启';

  @override
  String get permissionStatusLimited => '部分允许';

  @override
  String get permissionStatusDenied => '未开启';

  @override
  String get permissionStatusPermanentlyDenied => '已禁用';

  @override
  String get permissionStatusRestricted => '受限';

  @override
  String get permissionOpenSettings => '打开系统设置';

  @override
  String get permissionSettingsHint => '如果系统不再弹出授权提示，请在系统设置中手动开启。';

  @override
  String get permissionManageDialogTitle => '在系统设置中管理';

  @override
  String get permissionManageDialogMessage => '如需开启、关闭或调整该权限，请在系统设置中操作。';

  @override
  String get permissionGrantedToast => '权限已开启';

  @override
  String get permissionRequestDenied => '未获得权限，你可以稍后重试';

  @override
  String get permissionRequestFailed => '权限申请失败，请稍后重试';

  @override
  String get permissionUnsupportedTitle => '当前平台不支持权限管理';

  @override
  String get permissionUnsupportedDesc => '请在 iOS 或 Android 设备上管理应用权限。';

  @override
  String get permissionLoadFailed => '权限状态加载失败';

  @override
  String get permissionLoadFailedDesc => '请稍后重试';

  @override
  String courseCommentsCount(int count) {
    return '$count 条评价';
  }

  @override
  String get courseCommentsDistribution => '评分分布';

  @override
  String get courseCommentsAllTeachers => '统计本课程所有教师的已通过评价';

  @override
  String get courseCommentsEmpty => '暂无符合条件的课程评价。';

  @override
  String get appVersionTitle => '应用版本';

  @override
  String appVersionCheckSubtitle(String version) {
    return '当前版本 $version，点击检查更新';
  }

  @override
  String appVersionCurrentSubtitle(String version) {
    return '当前版本 $version';
  }

  @override
  String get appUpdateChecking => '正在检查更新…';

  @override
  String appUpdateAvailableTitle(String version) {
    return '发现新版本 $version';
  }

  @override
  String get appUpdateNoNotes => '本次更新包含功能改进与问题修复。';

  @override
  String get appUpdateDownload => '前往下载';

  @override
  String get appUpdateLater => '稍后再说';

  @override
  String get appUpdateIgnoreVersion => '忽略此版本';

  @override
  String get appUpdateUpToDate => '当前已是最新版本';

  @override
  String get appUpdateCheckFailed => '检查更新失败，请稍后重试';

  @override
  String get appUpdateOpenDownloadFailed => '无法打开下载链接，请稍后重试';

  @override
  String get appUpdateDownloadOpened => '已在浏览器中打开下载链接';

  @override
  String get settingsLiquidGlass => '液态玻璃';

  @override
  String get settingsLiquidGlassDesc => '开启后使用液态玻璃视觉效果';

  @override
  String get settingsLiquidGlassUnsupported => '当前设备或系统设置不支持，将使用毛玻璃效果';

  @override
  String get authSendingCode => '发送中...';

  @override
  String get authLoginVerifyTitle => '输入验证码';
}
