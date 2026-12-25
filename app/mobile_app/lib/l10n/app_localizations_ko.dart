// ignore: unused_import
import 'package:intl/intl.dart' as intl;

import 'app_localizations.dart';

// ignore_for_file: type=lint

/// The translations for Korean (`ko`).
class AppLocalizationsKo extends AppLocalizations {
  AppLocalizationsKo([String locale = 'ko']) : super(locale);

  @override
  String get toggleSidebar => '사이드바 전환';

  @override
  String get appTitle => '라이트허브';

  @override
  String get appSlogan => '캠퍼스 마켓';

  @override
  String get followSystem => '시스템 따르기';

  @override
  String get cancel => '취소';

  @override
  String get ok => '확인';

  @override
  String get confirm => '확인';

  @override
  String get retry => '재시도';

  @override
  String get reload => '새로고침';

  @override
  String get save => '저장';

  @override
  String get delete => '삭제';

  @override
  String get edit => '편집';

  @override
  String get search => '검색';

  @override
  String get submit => '제출';

  @override
  String get back => '뒤로';

  @override
  String get close => '닫기';

  @override
  String get done => '완료';

  @override
  String get next => '다음';

  @override
  String get yes => '예';

  @override
  String get no => '아니오';

  @override
  String get themeLight => '라이트';

  @override
  String get themeDark => '다크';

  @override
  String get themeSystem => '시스템 따르기';

  @override
  String get themeMode => '테마';

  @override
  String get themeSubtitle => '라이트, 다크 또는 시스템 따르기';

  @override
  String get themeHint => '탭하여 모드 변경';

  @override
  String get appearanceModeTitle => '테마 선택';

  @override
  String get tabHome => '홈';

  @override
  String get tabHot => '트렌드';

  @override
  String get homeTabLatest => '최신';

  @override
  String get tabNotifications => '알림';

  @override
  String get tabProfile => '마이페이지';

  @override
  String get tabTeacherComments => 'Courses';

  @override
  String get teacherCommentsTitle => '강의 평가';

  @override
  String get teacherCommentsSubtitle =>
      'Search teachers or courses to view reviews, or submit your own course experience.';

  @override
  String get teacherCommentsSearchPlaceholder => 'Search teacher or course';

  @override
  String get teacherCommentsSearch => 'Search';

  @override
  String get teacherCommentsEmptyTeacher => 'Not selected';

  @override
  String get teacherCommentsCurrentTeacher => 'Teacher';

  @override
  String get teacherCommentsAverageStar => 'Rating';

  @override
  String get teacherCommentsTotalCount => 'Reviews';

  @override
  String get teacherCommentsApprovedComments => 'Approved Reviews';

  @override
  String get teacherCommentsSearchFirst =>
      'Search a teacher or course to view reviews.';

  @override
  String get teacherCommentsNoApprovedComments => 'No approved reviews yet.';

  @override
  String get teacherCommentsEmptyList =>
      'No approved teacher course reviews yet.';

  @override
  String get teacherCommentsCreateTitle => 'Submit Review';

  @override
  String get teacherCommentsCreateSubtitle =>
      'Submissions enter AI review before they are shown publicly.';

  @override
  String get teacherCommentsLoginRequired => 'Log in to submit a review';

  @override
  String get teacherCommentsTeacherPlaceholder => 'Teacher name';

  @override
  String get teacherCommentsCoursePlaceholder => 'Course name';

  @override
  String get teacherCommentsStarLabel => 'Rating';

  @override
  String get teacherCommentsCommentPlaceholder =>
      'Course experience, teaching style, workload...';

  @override
  String get teacherCommentsSubmit => 'Submit Review';

  @override
  String get teacherCommentsSubmitted =>
      'Review submitted. It will appear after approval.';

  @override
  String get teacherCommentsTeacherRequired => 'Please enter a teacher name';

  @override
  String get teacherCommentsCourseRequired => 'Please enter a course name';

  @override
  String teacherCommentsCommentTooLong(int max) {
    return 'Review cannot exceed $max characters';
  }

  @override
  String get teacherCommentsNoComment => 'This review has no written comment.';

  @override
  String get teacherCommentsBrowse => 'Browse';

  @override
  String get teacherCommentsMyComments => 'My Reviews';

  @override
  String get teacherCommentsMineEmpty =>
      'You haven\'t submitted any reviews yet.';

  @override
  String get teacherCommentsMineLoadError =>
      'Failed to load your reviews. Please try again later.';

  @override
  String get teacherCommentsEdit => 'Edit';

  @override
  String get teacherCommentsDelete => 'Delete';

  @override
  String get teacherCommentsEditTitle => 'Edit Review';

  @override
  String get teacherCommentsEditSubtitle =>
      'Edited reviews are re-reviewed before being shown publicly.';

  @override
  String get teacherCommentsSave => 'Save';

  @override
  String get teacherCommentsUpdated =>
      'Review updated and re-submitted for review';

  @override
  String get teacherCommentsDeleted => 'Review deleted';

  @override
  String get teacherCommentsDeleteTitle => 'Delete Review';

  @override
  String get teacherCommentsDeleteDescription =>
      'This action cannot be undone. Are you sure you want to delete this review?';

  @override
  String get teacherCommentsStatusApproved => 'Approved';

  @override
  String get teacherCommentsStatusPending => 'Pending';

  @override
  String get authLogin => '로그인';

  @override
  String get authRegister => '회원가입';

  @override
  String get authForgotPassword => '비밀번호 찾기';

  @override
  String get authResetPassword => '비밀번호 재설정';

  @override
  String get authChangePassword => '비밀번호 변경';

  @override
  String get authLogout => '로그아웃';

  @override
  String get authLogoutDesc => '세션 지우기';

  @override
  String get authAccount => '계정';

  @override
  String get authPassword => '비밀번호';

  @override
  String get authVerificationCode => '인증 코드';

  @override
  String get authSendCode => '코드 전송';

  @override
  String get authAccountPlaceholder => '이메일 또는 전화번호';

  @override
  String get authPasswordPlaceholder => '비밀번호 입력';

  @override
  String get authCodePlaceholder => '6자리 코드';

  @override
  String get authNamePlaceholder => '이름 입력';

  @override
  String get authAccountHint => '이메일 또는 전화번호';

  @override
  String get authNewPassword => '새 비밀번호';

  @override
  String get authOldPassword => '현재 비밀번호';

  @override
  String get authConfirmPassword => '비밀번호 확인';

  @override
  String get authPasswordRequirement => '6자 이상, 대소문자 및 숫자 포함';

  @override
  String get authCodeLogin => '코드 로그인';

  @override
  String get authPasswordLogin => '비밀번호 로그인';

  @override
  String get authAlreadyHaveAccount => '계정이 있으신가요?';

  @override
  String get authNoAccount => '계정이 없으신가요?';

  @override
  String get authForgotPasswordPrompt => '비밀번호를 잊으셨나요?';

  @override
  String get authSendCodeSuccess => '인증 코드 전송됨';

  @override
  String get authSendCodeFailed => '코드 전송 실패';

  @override
  String get authLoginSuccess => '로그인 성공';

  @override
  String get authLoginFailed => '로그인 실패';

  @override
  String get authRegisterSuccess => '회원가입 완료';

  @override
  String get authRegisterFailed => '회원가입 실패';

  @override
  String get authResetFailed => '비밀번호 재설정 실패';

  @override
  String get authChangePasswordFailed => '비밀번호 변경 실패';

  @override
  String get authVerifyFailed => '인증 실패';

  @override
  String get authUsernameOrPasswordWrong => '아이디 또는 비밀번호 오류';

  @override
  String get authRegisterVerifyTitle => '회원가입 인증';

  @override
  String get authRegisterVerifyHint => '계정으로 전송된 코드를 입력하세요';

  @override
  String get authSelectAvatar => '아바타 선택';

  @override
  String get authRandomAvatar => '랜덤 생성';

  @override
  String get authPickFromGallery => '갤러리에서 선택';

  @override
  String get authTakePhoto => '사진 촬영';

  @override
  String get authResendCode => '코드 재전송';

  @override
  String get profileInfo => '프로필 정보';

  @override
  String get profileSecurity => '계정 보안';

  @override
  String get profileSocial => '소셜';

  @override
  String get profileBindings => '외부 연동';

  @override
  String get profileNickname => '닉네임';

  @override
  String get profileBio => '소개';

  @override
  String get profileEmail => '이메일';

  @override
  String get profilePhone => '전화번호';

  @override
  String get profileEmailVerified => '인증됨';

  @override
  String get profileEmailNotVerified => '미인증';

  @override
  String get profileVerifyEmail => '인증하기';

  @override
  String get profileVerifyEmailTitle => '이메일 인증';

  @override
  String get profileEnterCode => '인증 코드 입력';

  @override
  String get profileEnterCodeHint => '받은 코드를 입력하세요';

  @override
  String get profileConfirmVerify => '확인';

  @override
  String get profileNotLoggedIn => '로그인하지 않음';

  @override
  String get profileNotLoggedInDesc => '로그인하여 프로필을 확인하세요.';

  @override
  String get profileGoLogin => '로그인';

  @override
  String get profileEditProfile => '프로필 편집';

  @override
  String get profileSaveChanges => '변경사항 저장';

  @override
  String get profileSaving => '저장 중...';

  @override
  String get profileUpdated => '프로필 업데이트됨';

  @override
  String get profileUpdateFailed => '저장 실패';

  @override
  String get profileNoNickname => '닉네임 없음';

  @override
  String get profileNoBio => '소개 없음';

  @override
  String get profileNoEmail => '등록 안됨';

  @override
  String get profileClickToChangeAvatar => '탭하여 아바타 변경';

  @override
  String get profileChangePasswordTitle => '비밀번호 변경';

  @override
  String get profileChangePasswordDesc => '계정 비밀번호 업데이트';

  @override
  String get profileFollowBlock => '팔로우 및 차단';

  @override
  String get profileFollowBlockDesc => '팔로우 및 차단 관리';

  @override
  String get profileAbout => '정보';

  @override
  String get profileTerms => '이용약관';

  @override
  String get profileTermsDesc => '플랫폼 이용약관 보기';

  @override
  String get profilePrivacy => '개인정보처리방침';

  @override
  String get profilePrivacyDesc => '정보 보호 방법 알아보기';

  @override
  String get legalOpenInBrowser => '브라우저에서 열기';

  @override
  String get profileDisplaySettings => '디스플레이 설정';

  @override
  String get profileManageSocialDesc => '외부 플랫폼 연동 관리';

  @override
  String get profileNavTitle => '마이페이지';

  @override
  String get profilePublicProfile => '사용자 프로필';

  @override
  String get profileUnknownDate => '알 수 없음';

  @override
  String get profileEmailVerifySuccess => '이메일 인증 완료';

  @override
  String get profileSubmitting => '제출 중...';

  @override
  String get profileLogoutDesc => '세션 지우기';

  @override
  String get profileFollowers => '팔로워';

  @override
  String get profileFollowing => '팔로잉';

  @override
  String get profileFollow => '팔로우';

  @override
  String get profileUnfollow => '팔로우 중';

  @override
  String get profileBlock => '차단';

  @override
  String get profileUnblock => '차단됨';

  @override
  String get profileThisIsYou => '본인입니다';

  @override
  String get profileManageMyProfile => '프로필 관리';

  @override
  String get profileJoinDate => '가입일';

  @override
  String get profileOwnerLowkey => '아직 소개를 작성하지 않았습니다.';

  @override
  String get profileRecentPosts => '최근 게시물';

  @override
  String get profileRecentPostsSubtitle => '이 사용자의 최근 게시물';

  @override
  String get profileNoPublicPosts => '공개 게시물 없음';

  @override
  String get profileNoFollows => '팔로우 없음';

  @override
  String get profileReachedEnd => '더 이상 없습니다';

  @override
  String get postCreate => '글쓰기';

  @override
  String get postCreatePublishing => '게시 중...';

  @override
  String get postCreatePublish => '게시';

  @override
  String get postCreateTitle => '게시물 제목';

  @override
  String get postCreateTitleEmpty => '제목을 입력하세요';

  @override
  String postCreateTitleTooLong(int max) {
    return '제목은 $max자를 초과할 수 없습니다';
  }

  @override
  String get postCreateContent => '무슨 일이 있나요?';

  @override
  String get postCreateContentEmpty => '내용을 입력하거나 이미지를 추가하세요';

  @override
  String postCreateContentTooLong(int max) {
    return '내용은 $max자를 초과할 수 없습니다';
  }

  @override
  String get postCreateImages => '이미지';

  @override
  String get postCreateAddImages => '이미지 추가';

  @override
  String get postCreateNoImages => '선택된 이미지 없음';

  @override
  String get postCreateTag => '태그';

  @override
  String get postCreateNoTag => '태그 없음';

  @override
  String get postCreated => '게시 완료';

  @override
  String get postCreateFailed => '게시 실패';

  @override
  String get postUploading => '업로드 중...';

  @override
  String get postImagesUploadFailed => '이미지 업로드 실패';

  @override
  String get postDetail => '상세';

  @override
  String get postDetailTitle => '게시물 상세';

  @override
  String get postNotFound => '게시물 없음';

  @override
  String get postDeleted => '삭제된 게시물';

  @override
  String get postDeleteConfirm => '이 게시물을 삭제할까요?';

  @override
  String get postEdit => '게시물 편집';

  @override
  String get postNoComments => '댓글 없음';

  @override
  String get postWriteComment => '댓글 작성...';

  @override
  String get postCommentSent => '댓글 게시됨';

  @override
  String get postCommentFailed => '댓글 전송 실패';

  @override
  String get postShareTitle => 'LightHub 게시물';

  @override
  String postShareText(String name, String title) {
    return '$name님의 게시물: $title';
  }

  @override
  String get postCommentSortNewest => '최신순';

  @override
  String get postCommentSortOldest => '오래된순';

  @override
  String get postCommentSortHot => '인기순';

  @override
  String get postLoadMore => '더 보기';

  @override
  String get postLoading => '로딩 중...';

  @override
  String get postUserNotFound => '사용자 없음';

  @override
  String get postPleaseLogin => '로그인이 필요합니다';

  @override
  String get postImageSaveSuccess => '이미지 저장됨';

  @override
  String get postImageSaveFailed => '이미지 저장 실패';

  @override
  String get postTagTitle => '태그';

  @override
  String get postTagEmpty => '태그 게시물 없음';

  @override
  String get homeSearchPlaceholder => '게시물, 주제, 사용자 검색';

  @override
  String get homeEmpty => '게시물 없음';

  @override
  String get homeHotEmpty => '인기 게시물 없음';

  @override
  String get notificationTitle => '알림';

  @override
  String get notificationEmpty => '알림 없음';

  @override
  String get notificationPushSettings => '푸시 설정';

  @override
  String get notificationEmail => '이메일 알림';

  @override
  String get notificationEmailDesc => '답글 및 시스템 알림 수신';

  @override
  String get notificationCommentPush => '댓글 답글';

  @override
  String get notificationCommentPushDesc => '게시물이나 댓글에 답글 시 푸시';

  @override
  String get notificationHotListPush => '일간 인기';

  @override
  String get notificationHotListPushDesc => '매일 아침 인기 게시물 수신';

  @override
  String get notificationSaving => '저장 중...';

  @override
  String get notificationSaveSettings => '설정 저장';

  @override
  String get notificationSaved => '저장됨';

  @override
  String get notificationSaveFailed => '저장 실패';

  @override
  String get notificationTypeCommentReplyTitle => '답글';

  @override
  String notificationTypeCommentReplyContent(
    String commenterName,
    String bodySnippet,
  ) {
    return '$commenterName 님이 답글을 남겼습니다: $bodySnippet';
  }

  @override
  String get notificationTypePostReplyTitle => '새 댓글';

  @override
  String notificationTypePostReplyContent(
    String commenterName,
    String bodySnippet,
  ) {
    return '$commenterName 님이 게시물에 댓글을 남겼습니다: $bodySnippet';
  }

  @override
  String get notificationTypeHotListTitle => '🔥 오늘의 인기';

  @override
  String get notificationTypeHotListHeader => '모두가 이야기하는 주제:';

  @override
  String get notificationTypeReviewTitle => '검토 결과';

  @override
  String get notificationTypeReviewEntityPost => '게시물';

  @override
  String get notificationTypeReviewEntityComment => '댓글';

  @override
  String get notificationTypeReviewEntityTeacherComment => '교수 평가';

  @override
  String notificationTypeReviewApproved(String entity, String name) {
    return '$entity \'$name\' 승인되었습니다';
  }

  @override
  String notificationTypeReviewRejected(
    String entity,
    String name,
    String reason,
  ) {
    return '$entity \'$name\' 거부되었습니다: $reason';
  }

  @override
  String get notificationTypeSystemTitle => '시스템 알림';

  @override
  String get hotRank => '트렌드';

  @override
  String hotWatch(int count) {
    return '조회 $count';
  }

  @override
  String get likePost => '좋아요';

  @override
  String get dislikePost => '싫어요';

  @override
  String get verified => '인증됨';

  @override
  String get unverified => '미인증';

  @override
  String get dateJustNow => '방금';

  @override
  String dateMinutesAgo(int minutes) {
    return '$minutes분 전';
  }

  @override
  String dateHoursAgo(int hours) {
    return '$hours시간 전';
  }

  @override
  String dateDaysAgo(int days) {
    return '$days일 전';
  }

  @override
  String get dateYesterday => '어제';

  @override
  String get privacyPolicy => '개인정보처리방침';

  @override
  String get termsOfService => '이용약관';

  @override
  String get settingsTitle => '설정';

  @override
  String get settingsLanguage => '언어';

  @override
  String get settingsLanguageTitle => '언어 설정';

  @override
  String successUploadImages(int count) {
    return '$count개 이미지 업로드 완료';
  }

  @override
  String get errorGeneral => '작업 실패';

  @override
  String get errorNetworkTimeout => '연결 시간 초과';

  @override
  String get errorNetworkFailed => '네트워크 연결 실패';

  @override
  String get errorRequestCancelled => '요청 취소됨';

  @override
  String get errorFileUnsupported => '지원되지 않는 파일 형식';

  @override
  String get errorFileNotFound => '파일을 찾을 수 없음';

  @override
  String get errorFileUploadFailed => '파일 업로드 실패';

  @override
  String get errorAvatarUploadFailed => '아바타 업로드 실패';

  @override
  String get errorServerError => '서버 오류';

  @override
  String get errorMessage_k1001 => '잘못된 요청 형식';

  @override
  String get errorMessage_k2001 => '사용자 없음';

  @override
  String get errorMessage_k2002 => '이미 존재하는 계정';

  @override
  String get errorMessage_k2003 => '사용자 없음 또는 비밀번호 오류';

  @override
  String get errorMessage_k2004 => '비활성화된 계정';

  @override
  String get errorMessage_k3001 => '유효하지 않거나 만료된 코드';

  @override
  String get errorMessage_k3002 => '등록 세션 만료';

  @override
  String get errorMessage_k3003 => '유효하지 않거나 만료된 코드';

  @override
  String get errorMessage_k4001 => '권한 부족';

  @override
  String get errorMessage_k4002 => '유효하지 않거나 만료된 토큰';

  @override
  String get errorMessage_k5001 => '게시물 없음';

  @override
  String get errorMessage_k5002 => '댓글 없음';

  @override
  String get errorMessage_k6001 => '작업 실패';

  @override
  String get errorMessage_k6002 => '캐시 작업 실패';

  @override
  String get errorMessage_k6003 => '외부 서비스 호출 실패';

  @override
  String get errorMessage_k7001 => '팔로우 실패';

  @override
  String get errorMessage_k7002 => '언팔로우 실패';

  @override
  String get errorMessage_k7003 => '차단 실패';

  @override
  String get errorMessage_k7004 => '차단 해제 실패';

  @override
  String get errorMessage_k8001 => '지원되지 않는 파일 형식';

  @override
  String get errorMessage_k8002 => '파일 크기 초과';

  @override
  String get errorMessage_k9001 => '콘텐츠 검토 실패';

  @override
  String get errorMessage_k10001 => '지원되지 않는 OAuth';

  @override
  String get oauthGithub => 'GitHub';

  @override
  String get oauthGoogle => 'Google';

  @override
  String get oauthWeixin => 'WeChat';

  @override
  String get oauthOurs => '캠퍼스 계정';

  @override
  String get oauthOtherMethods => '다른 로그인 방법';

  @override
  String get oauthBindTitle => '외부 계정 연동';

  @override
  String get oauthBindSuccess => '연동 완료';

  @override
  String get oauthBindFailed => '연동 실패';

  @override
  String get oauthUnbind => '연동 해제';

  @override
  String get oauthUnbindConfirm => '연동을 해제할까요?';

  @override
  String get oauthGoBind => '연동';

  @override
  String get oauthNotBound => '연동 안됨';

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
  String get validatorAccountRequired => '계정을 입력하세요';

  @override
  String get validatorPasswordRequired => '비밀번호를 입력하세요';

  @override
  String get validatorCodeRequired => '인증 코드를 입력하세요';

  @override
  String get validatorNameRequired => '표시명을 입력하세요';

  @override
  String validatorNameTooLong(int max) {
    return '이름은 $max자를 초과할 수 없습니다';
  }

  @override
  String get validatorConfirmPasswordMismatch => '비밀번호 불일치';

  @override
  String get validatorPasswordWeak => '6자 이상, 대소문자 및 숫자 포함';

  @override
  String get validatorEmailInvalid => '유효한 이메일 입력';

  @override
  String get oauthWebViewCantReceive => '로그인 콜백 수신 실패';

  @override
  String get oauthWebViewCantOpenBrowser => '브라우저 열기 실패';

  @override
  String get oauthWebViewCantInitiate => '인증 시작 실패';

  @override
  String get oauthWebViewLoginFailed => '로그인 실패, 토큰 없음';

  @override
  String get oauthWebViewOpenBrowser => '브라우저 열기';

  @override
  String get oauthWebViewAuthorizeInBrowser => '브라우저에서 인증 완료';

  @override
  String get oauthWebViewAutoReturn => '완료 후 자동으로 복귀';

  @override
  String get oauthWebViewOpening => '열기';

  @override
  String get oauthWebViewReopen => '다시 열기';

  @override
  String oauthBindProvider(String provider) {
    return '$provider 연동';
  }

  @override
  String oauthLoginProvider(String provider) {
    return '$provider 로그인';
  }

  @override
  String get verifyCodeSentContinue => '코드 전송됨, 비밀번호 재설정 계속';

  @override
  String get loginFailedCheckAccount => '로그인 실패, 계정 확인';

  @override
  String get loginFailedCheckCode => '로그인 실패, 코드 확인';

  @override
  String get displayName => '표시명';

  @override
  String get uploadingImages => '이미지 업로드 중...';

  @override
  String postWatchCount(int count) {
    return '조회 $count';
  }

  @override
  String get commentBindingSuccess => '연동 완료';

  @override
  String get commentBindingSuccessRefreshFailed => '연동 완료, 프로필 새로고침 실패';

  @override
  String get postEditTitle => '게시물 편집';

  @override
  String get postDeleteTitle => '게시물 삭제';

  @override
  String get postSelectTag => '태그 선택';

  @override
  String get postTagAdminPreset => '관리자가 설정한 태그';

  @override
  String get postEmptyCommentCTA => '의견을 공유하고 첫 댓글을 남겨보세요.';

  @override
  String postCommentCount(int count) {
    return '댓글 $count';
  }

  @override
  String get passwordResetSuccess => '비밀번호 재설정 완료, 다시 로그인';

  @override
  String get registerComplete => '가입 완료, 로그인하세요';

  @override
  String get goBack => '뒤로';

  @override
  String codeSentToAccount(String account) {
    return '$account (으)로 코드 전송됨';
  }

  @override
  String get codeMinLength => '코드는 4자 이상이어야 합니다';

  @override
  String get regenerateInstructions => '재설정 안내 다시 받기';

  @override
  String get passwordNewPlaceholder => '새 비밀번호';

  @override
  String get passwordRequirementHint => '비밀번호, 6자 이상 대소문자 숫자';

  @override
  String get authAgreeToTermsPrefix => '다음을 읽고 동의합니다';

  @override
  String get authAnd => '및';

  @override
  String get authMustAgreeTerms => '이용약관과 개인정보처리방침을 읽고 동의해 주세요';

  @override
  String get noTagAvailable => '사용 가능한 태그 없음';

  @override
  String get enterTagPage => '태그 페이지';

  @override
  String get chooseTagHint => '태그를 선택하여 게시물을 확인하세요.';

  @override
  String get unnamedTag => '이름 없는 태그';

  @override
  String get waitFirstPoster => '첫 게시자를 기다리거나 새로고침하세요.';

  @override
  String get tryDifferentKeyword => '다른 키워드로 검색하세요';

  @override
  String get refreshingPosts => '게시물 새로고침...';

  @override
  String get searching => '검색 중...';

  @override
  String get loadingFailed => '로딩 실패';

  @override
  String get hotListEmpty => '인기 목록 없음';

  @override
  String get hotListEmptyDesc => '인기 게시물이 여기에 표시됩니다.';

  @override
  String get validatorCodeRequiredToken => '인증 코드 또는 토큰 입력';

  @override
  String validatorAccountTooLong(int max) {
    return '계정은 $max자를 초과할 수 없습니다';
  }

  @override
  String get validatorEmailOrPhoneRequired => '유효한 이메일 또는 전화번호 입력';

  @override
  String get validatorPasswordMinLength => '비밀번호 6자 이상';

  @override
  String get reply => '답글';

  @override
  String get editPostAction => '편집';

  @override
  String get deletePostAction => '삭제';

  @override
  String get share => '공유';

  @override
  String get myProfile => '내 프로필';

  @override
  String get nextExit => '앱을 종료하려면 다시 누르세요';

  @override
  String get anonymousUser => '익명 사용자';

  @override
  String get postUnnamed => '제목 없는 게시물';

  @override
  String get postNoContent => '이 게시물에는 내용이 없습니다.';

  @override
  String get postNoContentDesc => '이 게시물에는 설명이 없습니다.';

  @override
  String get postNoDescription => '이 게시물에는 아직 설명이 없습니다.';

  @override
  String get postDetailNotFound => '게시물 상세를 찾을 수 없음';

  @override
  String get postDataEmpty => '게시물 데이터가 비어 있음';

  @override
  String postCommentTooLong(int max) {
    return '댓글은 $max자를 초과할 수 없습니다';
  }

  @override
  String get postUpdated => '게시물이 업데이트됨';

  @override
  String get replyComment => '댓글에 답글';

  @override
  String get replyHint => '답글 내용 입력';

  @override
  String get replySent => '답글 전송됨';

  @override
  String get editCommentTitle => '댓글 편집';

  @override
  String get editCommentHint => '댓글 내용 업데이트';

  @override
  String get commentUpdated => '댓글 업데이트됨';

  @override
  String get commentDeleteConfirm => '이 댓글을 삭제할까요?';

  @override
  String get commentDeleted => '댓글 삭제됨';

  @override
  String get shareFailed => '공유 실패, 나중에 다시 시도하세요';

  @override
  String get shareImageFailed => '이미지 전달 실패';

  @override
  String get noPhotoPermission => '사진 라이브러리 권한이 없습니다';

  @override
  String get imageSaveFailed => '이미지 저장 실패';

  @override
  String get imageActions => '이미지 작업';

  @override
  String imageCurrentPosition(int current, int total) {
    return '이미지: $current / $total';
  }

  @override
  String get saveImageAction => '이미지 저장';

  @override
  String get forwardImage => '이미지 전달';

  @override
  String get forwardImageTitle => '이미지 전달';

  @override
  String blockConfirmMessage(String name) {
    return '$name님을 차단할까요? 차단 후에는 게시물을 볼 수 없습니다.';
  }

  @override
  String get blockSuccess => '사용자가 차단됨';

  @override
  String get tagUnavailableTitle => '태그 사용 불가';

  @override
  String get tagNotFoundDesc => '태그를 찾을 수 없습니다.';

  @override
  String get tagGoHome => '홈으로';

  @override
  String get tagSearchPlaceholder => '이 태그의 게시물 검색';

  @override
  String get tagNoPostsDesc => '더 많은 콘텐츠가 공유되면 여기에 게시물이 표시됩니다.';

  @override
  String get tagNoSearchResultsDesc => '다른 키워드를 시도해 보세요.';

  @override
  String get tagRefreshingPosts => '게시물 새로고침 중...';

  @override
  String get tagSearching => '검색 중...';

  @override
  String get homeNoSearchResults => '일치하는 게시물 없음';

  @override
  String get captchaFailed => '인증 가져오기 실패, 다시 시도하세요';

  @override
  String get captchaVerifyFailed => '인증 실패, 다시 시도하세요';

  @override
  String get captchaComplete => '인증을 완료해 주세요';

  @override
  String get captchaDragSlider => '슬라이더를 드래그하여 퍼즐 정렬';

  @override
  String get captchaDragComplete => '슬라이더를 드래그하여 완료';

  @override
  String get captchaRefreshLabel => '새로고침';

  @override
  String get passwordChanged => '비밀번호 변경 성공';

  @override
  String get currentPasswordPlaceholder => '현재 비밀번호';

  @override
  String get enterCurrentPassword => '현재 비밀번호를 입력하세요';

  @override
  String get newPasswordPlaceholder => '새 비밀번호, 6자 이상';

  @override
  String get enterNewPassword => '새 비밀번호를 입력하세요';

  @override
  String passwordMinLength(int min) {
    return '비밀번호는 $min자 이상이어야 합니다';
  }

  @override
  String passwordMaxLength(int max) {
    return '비밀번호는 $max자를 초과할 수 없습니다';
  }

  @override
  String get confirmPasswordPlaceholder => '새 비밀번호 확인';

  @override
  String get passwordsMismatch => '비밀번호가 일치하지 않습니다';

  @override
  String get profileBioPlaceholder => '소개';

  @override
  String profileBioTooLong(int max) {
    return '소개는 $max자를 초과할 수 없습니다';
  }

  @override
  String get profileNotSet => '설정 안 됨';

  @override
  String get profileConfirmLogout => '로그아웃 확인?';

  @override
  String get profileConfirmLogoutDesc => '로그아웃하면 현재 세션이 지워집니다.';

  @override
  String get profileUnfollowLabel => '언팔로우';

  @override
  String get profileUnblockLabel => '차단 해제';

  @override
  String get profileFollowingEmptyDesc => '관심 있는 사용자를 발견하고 팔로우하세요';

  @override
  String get profileBlockListEmptyDesc => '차단 목록이 비어 있습니다';

  @override
  String get profileLoadFailed => '프로필 로드 실패';

  @override
  String get userInfoLoadFailed => '사용자 정보 로드 실패';

  @override
  String get bindingTitle => '외부 연동';

  @override
  String get bindingSubtitle => '빠른 로그인을 위해 계정을 외부 플랫폼과 연동';

  @override
  String get bindingFirstWarning => '연동 해제 전에 이메일 또는 전화번호를 연동하세요';

  @override
  String bindingUnbindCheckTitle(String provider) {
    return '$provider 연동 해제';
  }

  @override
  String get bindingUnbindCheckDesc => '연동 해제 전에 이메일 또는 전화 인증이 필요합니다.';

  @override
  String get bindingContinue => '계속';

  @override
  String bindingUnboundSuccess(String provider) {
    return '$provider 연동 해제됨';
  }

  @override
  String get bindingBound => '연동됨';

  @override
  String get bindingUnbind => '해제';

  @override
  String get bindingGoBind => '연동';

  @override
  String get bindingEmailTab => '이메일';

  @override
  String get bindingPhoneTab => '전화';

  @override
  String get bindingCodeSent => '인증 코드 전송됨';

  @override
  String get bindingEnterCode => '인증 코드를 입력하세요';

  @override
  String bindingUnbindTitle(String provider) {
    return '$provider 연동 해제';
  }

  @override
  String get bindingUnbindDesc => '코드를 받을 방법을 선택하세요.';

  @override
  String get bindingSendCode => '전송';

  @override
  String get bindingSending => '전송 중';

  @override
  String get bindingConfirmUnbind => '해제 확인';

  @override
  String get bindingUnbinding => '해제 중...';

  @override
  String codeResendAfterSeconds(int seconds) {
    return '$seconds초 후 재전송';
  }

  @override
  String get pushNotificationChannelName => 'LightHub 알림';

  @override
  String get pushNotificationChannelDesc => '댓글 답글, 트렌드 업데이트 및 시스템 알림';

  @override
  String get pushTokenUpdateFailed => '푸시 토큰 업데이트 실패';

  @override
  String get serviceErrorFollow => '팔로우 서비스 응답 형식 오류';

  @override
  String get serviceErrorNotification => '알림 응답 형식 오류';

  @override
  String get serviceErrorComment => '댓글 목록 응답 형식 오류';

  @override
  String get serviceErrorUser => '사용자 서비스 응답 형식 오류';

  @override
  String get serviceErrorPost => '게시물 목록 응답 형식 오류';

  @override
  String get detailLoadFailed => '상세 로드 실패';

  @override
  String get tokenRefreshIncomplete => '토큰 갱신 실패: 불완전한 데이터';

  @override
  String get changeActionLabel => '변경';

  @override
  String get editedLabel => '편집됨';

  @override
  String lastUpdatedLabel(String date) {
    return '마지막 업데이트: $date';
  }

  @override
  String get feedbackTitle => '의견 보내기';

  @override
  String get feedbackSubtitle => '문제를 신고하거나 개선 사항을 제안해 주세요';

  @override
  String get feedbackContentLabel => '설명';

  @override
  String get feedbackContentPlaceholder => '발생한 문제를 설명해 주세요';

  @override
  String get feedbackContentRequired => '문제를 설명해 주세요';

  @override
  String get feedbackContactLabel => '연락처';

  @override
  String get feedbackContactPlaceholder => '전화번호 / 이메일 / QQ 등';

  @override
  String get feedbackContactRequired => '연락처를 입력해 주세요';

  @override
  String get feedbackImagesLabel => '이미지 (선택 사항, 최대 6장)';

  @override
  String get feedbackAddImage => '이미지 추가';

  @override
  String get feedbackSubmitting => '제출 중…';

  @override
  String get feedbackSubmitSuccess => '의견이 제출되었습니다. 지원해 주셔서 감사합니다!';

  @override
  String get feedbackPickImageFailed => '이미지를 선택하지 못했습니다. 다시 시도해 주세요';

  @override
  String get feedbackImageTooMany => '이미지는 최대 6장까지';

  @override
  String get profileAppSettings => '앱 설정';

  @override
  String get permissionSettingsTitle => '권한 관리';

  @override
  String get permissionSettingsEntryDesc => '앱이 요청하는 시스템 권한을 확인합니다';

  @override
  String get permissionSettingsIntro =>
      'LightHub는 관련 기능을 사용할 때만 권한을 요청합니다. 시스템마다 표시되는 권한이 다를 수 있으며, 여기에서 상태를 확인하거나 시스템 설정에서 언제든지 변경할 수 있습니다.';

  @override
  String get permissionSectionTitle => '시스템 권한';

  @override
  String permissionSummary(int granted, int total) {
    return '사용 중 $granted / $total개';
  }

  @override
  String get permissionNotificationsTitle => '알림';

  @override
  String get permissionNotificationsDesc => '댓글 답글, 인기글 알림, 시스템 메시지를 받습니다';

  @override
  String get permissionCameraTitle => '카메라';

  @override
  String get permissionCameraDesc => '프로필과 게시물 이미지를 촬영합니다';

  @override
  String get permissionCameraNeeded => '카메라 권한이 꺼져 있습니다. 시스템 설정에서 켜 주세요';

  @override
  String get permissionPhotosTitle => '사진';

  @override
  String get permissionPhotosDesc => '앨범에서 이미지를 선택하거나 게시물 이미지를 저장합니다';

  @override
  String get permissionStatusGranted => '사용 중';

  @override
  String get permissionStatusLimited => '일부 허용';

  @override
  String get permissionStatusDenied => '사용 안 함';

  @override
  String get permissionStatusPermanentlyDenied => '차단됨';

  @override
  String get permissionStatusRestricted => '제한됨';

  @override
  String get permissionOpenSettings => '시스템 설정 열기';

  @override
  String get permissionSettingsHint =>
      '시스템에서 권한 요청 창이 더 이상 표시되지 않으면 시스템 설정에서 직접 켜 주세요.';

  @override
  String get permissionManageDialogTitle => '시스템 설정에서 관리';

  @override
  String get permissionManageDialogMessage =>
      '이 권한을 켜거나 끄거나 조정하려면 시스템 설정에서 변경해 주세요.';

  @override
  String get permissionGrantedToast => '권한이 켜졌습니다';

  @override
  String get permissionRequestDenied => '권한을 얻지 못했습니다. 나중에 다시 시도해 주세요';

  @override
  String get permissionRequestFailed => '권한 요청에 실패했습니다. 나중에 다시 시도해 주세요';

  @override
  String get permissionUnsupportedTitle => '현재 플랫폼에서는 권한 관리를 지원하지 않습니다';

  @override
  String get permissionUnsupportedDesc => 'iOS 또는 Android 기기에서 앱 권한을 관리해 주세요.';

  @override
  String get permissionLoadFailed => '권한 상태를 불러오지 못했습니다';

  @override
  String get permissionLoadFailedDesc => '나중에 다시 시도해 주세요';

  @override
  String courseCommentsCount(int count) {
    return '$count 개의 평가';
  }

  @override
  String get courseCommentsDistribution => '평점 분포';

  @override
  String get courseCommentsAllTeachers => '이 강의의 모든 교수에 대한 승인된 평가를 포함합니다';

  @override
  String get courseCommentsEmpty => '승인된 평가가 있는 강의가 없습니다.';

  @override
  String get appVersionTitle => '앱 버전';

  @override
  String appVersionCheckSubtitle(String version) {
    return '버전 $version · 탭하여 업데이트 확인';
  }

  @override
  String appVersionCurrentSubtitle(String version) {
    return '버전 $version';
  }

  @override
  String get appUpdateChecking => '업데이트 확인 중…';

  @override
  String appUpdateAvailableTitle(String version) {
    return '새 버전 $version';
  }

  @override
  String get appUpdateNoNotes => '이번 업데이트에는 기능 개선 및 버그 수정이 포함되어 있습니다.';

  @override
  String get appUpdateDownload => '다운로드';

  @override
  String get appUpdateLater => '나중에';

  @override
  String get appUpdateIgnoreVersion => '이 버전 무시';

  @override
  String get appUpdateUpToDate => '이미 최신 버전입니다';

  @override
  String get appUpdateCheckFailed => '업데이트 확인에 실패했습니다. 잠시 후 다시 시도해 주세요.';

  @override
  String get appUpdateOpenDownloadFailed => '다운로드 링크를 열 수 없습니다.';

  @override
  String get appUpdateDownloadOpened => '브라우저에서 다운로드 링크를 열었습니다';

  @override
  String get settingsLiquidGlass => 'Liquid Glass';

  @override
  String get settingsLiquidGlassDesc => '빛이 굴절되는 Liquid Glass 효과 사용';

  @override
  String get settingsLiquidGlassUnsupported =>
      '현재 기기 또는 대비 설정에서는 지원되지 않아 반투명 유리 효과가 사용됩니다';

  @override
  String get authSendingCode => '전송 중...';

  @override
  String get authLoginVerifyTitle => '인증 코드 입력';
}
