// ignore: unused_import
import 'package:intl/intl.dart' as intl;

import 'app_localizations.dart';

// ignore_for_file: type=lint

/// The translations for English (`en`).
class AppLocalizationsEn extends AppLocalizations {
  AppLocalizationsEn([String locale = 'en']) : super(locale);

  @override
  String get toggleSidebar => 'Toggle sidebar';

  @override
  String get appTitle => 'LightHub';

  @override
  String get appSlogan => 'Campus Market';

  @override
  String get followSystem => 'Follow System';

  @override
  String get cancel => 'Cancel';

  @override
  String get ok => 'OK';

  @override
  String get confirm => 'Confirm';

  @override
  String get retry => 'Retry';

  @override
  String get reload => 'Reload';

  @override
  String get save => 'Save';

  @override
  String get delete => 'Delete';

  @override
  String get edit => 'Edit';

  @override
  String get search => 'Search';

  @override
  String get submit => 'Submit';

  @override
  String get back => 'Back';

  @override
  String get close => 'Close';

  @override
  String get done => 'Done';

  @override
  String get next => 'Next';

  @override
  String get yes => 'Yes';

  @override
  String get no => 'No';

  @override
  String get themeLight => 'Light';

  @override
  String get themeDark => 'Dark';

  @override
  String get themeSystem => 'Follow System';

  @override
  String get themeMode => 'Theme Mode';

  @override
  String get themeSubtitle => 'Switch between light, dark or follow system';

  @override
  String get themeHint => 'Tap to change display mode';

  @override
  String get appearanceModeTitle => 'Choose Appearance';

  @override
  String get tabHome => 'Home';

  @override
  String get tabHot => 'Trending';

  @override
  String get homeTabLatest => 'Latest';

  @override
  String get tabNotifications => 'Notifications';

  @override
  String get tabProfile => 'Me';

  @override
  String get tabTeacherComments => 'Courses';

  @override
  String get teacherCommentsTitle => 'Course reviews';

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
  String get authLogin => 'Log in';

  @override
  String get authRegister => 'Sign up';

  @override
  String get authForgotPassword => 'Forgot Password';

  @override
  String get authResetPassword => 'Reset Password';

  @override
  String get authChangePassword => 'Change Password';

  @override
  String get authLogout => 'Log out';

  @override
  String get authLogoutDesc => 'Clear current session';

  @override
  String get authAccount => 'Account';

  @override
  String get authPassword => 'Password';

  @override
  String get authVerificationCode => 'Verification Code';

  @override
  String get authSendCode => 'Send Code';

  @override
  String get authAccountPlaceholder => 'Email or phone number';

  @override
  String get authPasswordPlaceholder => 'Enter password';

  @override
  String get authCodePlaceholder => '6-digit code';

  @override
  String get authNamePlaceholder => 'Choose a display name';

  @override
  String get authAccountHint => 'Email or phone number';

  @override
  String get authNewPassword => 'New Password';

  @override
  String get authOldPassword => 'Current Password';

  @override
  String get authConfirmPassword => 'Confirm Password';

  @override
  String get authPasswordRequirement =>
      'At least 6 chars with uppercase, lowercase & digit';

  @override
  String get authCodeLogin => 'Code Login';

  @override
  String get authPasswordLogin => 'Password Login';

  @override
  String get authAlreadyHaveAccount => 'Already have an account? Log in';

  @override
  String get authNoAccount => 'Don\'t have an account? Sign up';

  @override
  String get authForgotPasswordPrompt => 'Forgot password?';

  @override
  String get authSendCodeSuccess => 'Verification code sent';

  @override
  String get authSendCodeFailed => 'Failed to send code, try again later';

  @override
  String get authLoginSuccess => 'Login successful';

  @override
  String get authLoginFailed => 'Login failed, try again later';

  @override
  String get authRegisterSuccess => 'Registration successful';

  @override
  String get authRegisterFailed => 'Registration failed, try again later';

  @override
  String get authResetFailed => 'Password reset failed, try again later';

  @override
  String get authChangePasswordFailed =>
      'Password change failed, try again later';

  @override
  String get authVerifyFailed => 'Verification failed, try again later';

  @override
  String get authUsernameOrPasswordWrong => 'Incorrect username or password';

  @override
  String get authRegisterVerifyTitle => 'Verify Registration';

  @override
  String get authRegisterVerifyHint => 'Enter the code sent to your account';

  @override
  String get authSelectAvatar => 'Select Avatar';

  @override
  String get authRandomAvatar => 'Random Generate';

  @override
  String get authPickFromGallery => 'From Gallery';

  @override
  String get authTakePhoto => 'Take Photo';

  @override
  String get authResendCode => 'Resend Code';

  @override
  String get profileInfo => 'Profile Info';

  @override
  String get profileSecurity => 'Account Security';

  @override
  String get profileSocial => 'Social';

  @override
  String get profileBindings => 'Third-party Bindings';

  @override
  String get profileNickname => 'Nickname';

  @override
  String get profileBio => 'Bio';

  @override
  String get profileEmail => 'Email';

  @override
  String get profilePhone => 'Phone';

  @override
  String get profileEmailVerified => 'Verified';

  @override
  String get profileEmailNotVerified => 'Not verified';

  @override
  String get profileVerifyEmail => 'Verify';

  @override
  String get profileVerifyEmailTitle => 'Email Verification';

  @override
  String get profileEnterCode => 'Enter verification code';

  @override
  String get profileEnterCodeHint => 'Enter the code you received';

  @override
  String get profileConfirmVerify => 'Confirm';

  @override
  String get profileNotLoggedIn => 'Not logged in';

  @override
  String get profileNotLoggedInDesc =>
      'Log in to view your profile and manage settings.';

  @override
  String get profileGoLogin => 'Log in';

  @override
  String get profileEditProfile => 'Edit Profile';

  @override
  String get profileSaveChanges => 'Save Changes';

  @override
  String get profileSaving => 'Saving...';

  @override
  String get profileUpdated => 'Profile updated';

  @override
  String get profileUpdateFailed => 'Save failed, try again later';

  @override
  String get profileNoNickname => 'No nickname set';

  @override
  String get profileNoBio => 'No bio yet';

  @override
  String get profileNoEmail => 'Not bound';

  @override
  String get profileClickToChangeAvatar => 'Tap to change avatar';

  @override
  String get profileChangePasswordTitle => 'Change Password';

  @override
  String get profileChangePasswordDesc => 'Update account password';

  @override
  String get profileFollowBlock => 'Follow & Block';

  @override
  String get profileFollowBlockDesc => 'Manage followed users and block list';

  @override
  String get profileAbout => 'About';

  @override
  String get profileTerms => 'Terms of Service';

  @override
  String get profileTermsDesc => 'View platform usage terms';

  @override
  String get profilePrivacy => 'Privacy Policy';

  @override
  String get profilePrivacyDesc => 'Learn how we protect your information';

  @override
  String get legalOpenInBrowser => 'Open in Browser';

  @override
  String get profileDisplaySettings => 'Display Settings';

  @override
  String get profileManageSocialDesc =>
      'Manage Github, Google and other platform connections';

  @override
  String get profileNavTitle => 'Me';

  @override
  String get profilePublicProfile => 'User Profile';

  @override
  String get profileUnknownDate => 'Unknown';

  @override
  String get profileEmailVerifySuccess => 'Email verified';

  @override
  String get profileSubmitting => 'Submitting...';

  @override
  String get profileLogoutDesc => 'Clear current session';

  @override
  String get profileFollowers => 'Followers';

  @override
  String get profileFollowing => 'Following';

  @override
  String get profileFollow => 'Follow';

  @override
  String get profileUnfollow => 'Following';

  @override
  String get profileBlock => 'Block';

  @override
  String get profileUnblock => 'Blocked';

  @override
  String get profileThisIsYou => 'This is you';

  @override
  String get profileManageMyProfile => 'Manage My Profile';

  @override
  String get profileJoinDate => 'Joined';

  @override
  String get profileOwnerLowkey =>
      'This person is low-key and hasn\'t written a bio yet.';

  @override
  String get profileRecentPosts => 'Recent Posts';

  @override
  String get profileRecentPostsSubtitle =>
      'See what this student has shared on LightHub.';

  @override
  String get profileNoPublicPosts => 'No public posts yet';

  @override
  String get profileNoFollows => 'Not following anyone';

  @override
  String get profileReachedEnd => 'You\'ve reached the end';

  @override
  String get postCreate => 'New Post';

  @override
  String get postCreatePublishing => 'Publishing...';

  @override
  String get postCreatePublish => 'Publish';

  @override
  String get postCreateTitle => 'Post title';

  @override
  String get postCreateTitleEmpty => 'Please enter a title';

  @override
  String postCreateTitleTooLong(int max) {
    return 'Title cannot exceed $max characters';
  }

  @override
  String get postCreateContent => 'Share what\'s happening...';

  @override
  String get postCreateContentEmpty => 'Please enter content or add an image';

  @override
  String postCreateContentTooLong(int max) {
    return 'Content cannot exceed $max characters';
  }

  @override
  String get postCreateImages => 'Images';

  @override
  String get postCreateAddImages => 'Add Images';

  @override
  String get postCreateNoImages => 'No images selected';

  @override
  String get postCreateTag => 'Tag';

  @override
  String get postCreateNoTag => 'No tag';

  @override
  String get postCreated => 'Post published';

  @override
  String get postCreateFailed => 'Failed to create post';

  @override
  String get postUploading => 'Uploading...';

  @override
  String get postImagesUploadFailed => 'Image upload failed';

  @override
  String get postDetail => 'Details';

  @override
  String get postDetailTitle => 'Post Details';

  @override
  String get postNotFound => 'Post not found';

  @override
  String get postDeleted => 'Post deleted';

  @override
  String get postDeleteConfirm => 'Delete this post?';

  @override
  String get postEdit => 'Edit Post';

  @override
  String get postNoComments => 'No comments yet';

  @override
  String get postWriteComment => 'Write a comment...';

  @override
  String get postCommentSent => 'Comment posted';

  @override
  String get postCommentFailed => 'Failed to send comment';

  @override
  String get postShareTitle => 'Post from LightHub';

  @override
  String postShareText(String name, String title) {
    return 'Post by $name: $title';
  }

  @override
  String get postCommentSortNewest => 'Newest';

  @override
  String get postCommentSortOldest => 'Oldest';

  @override
  String get postCommentSortHot => 'Hottest';

  @override
  String get postLoadMore => 'Load more';

  @override
  String get postLoading => 'Loading...';

  @override
  String get postUserNotFound => 'User not found';

  @override
  String get postPleaseLogin => 'Please log in first';

  @override
  String get postImageSaveSuccess => 'Image saved to gallery';

  @override
  String get postImageSaveFailed => 'Image save failed';

  @override
  String get postTagTitle => 'Tags';

  @override
  String get postTagEmpty => 'No posts under this tag yet';

  @override
  String get homeSearchPlaceholder => 'Search posts, topics or users';

  @override
  String get homeEmpty => 'No posts yet';

  @override
  String get homeHotEmpty => 'No trending posts';

  @override
  String get notificationTitle => 'Notifications';

  @override
  String get notificationEmpty => 'No notifications yet';

  @override
  String get notificationPushSettings => 'Push Settings';

  @override
  String get notificationEmail => 'Email Notifications';

  @override
  String get notificationEmailDesc =>
      'Receive email for replies and system notices';

  @override
  String get notificationCommentPush => 'Comment Replies';

  @override
  String get notificationCommentPushDesc =>
      'Push when someone replies to your post or comment';

  @override
  String get notificationHotListPush => 'Daily Hot List';

  @override
  String get notificationHotListPushDesc =>
      'Receive the hottest posts every morning';

  @override
  String get notificationSaving => 'Saving...';

  @override
  String get notificationSaveSettings => 'Save Settings';

  @override
  String get notificationSaved => 'Settings saved';

  @override
  String get notificationSaveFailed => 'Save failed';

  @override
  String get notificationTypeCommentReplyTitle => 'Reply';

  @override
  String notificationTypeCommentReplyContent(
    String commenterName,
    String bodySnippet,
  ) {
    return '$commenterName replied to you: $bodySnippet';
  }

  @override
  String get notificationTypePostReplyTitle => 'New Comment';

  @override
  String notificationTypePostReplyContent(
    String commenterName,
    String bodySnippet,
  ) {
    return '$commenterName commented on your post: $bodySnippet';
  }

  @override
  String get notificationTypeHotListTitle => '🔥 Today\'s Hot List';

  @override
  String get notificationTypeHotListHeader =>
      'See what everyone is talking about:';

  @override
  String get notificationTypeReviewTitle => 'Review Result';

  @override
  String get notificationTypeReviewEntityPost => 'your post';

  @override
  String get notificationTypeReviewEntityComment => 'your comment';

  @override
  String get notificationTypeReviewEntityTeacherComment =>
      'your teacher comment';

  @override
  String notificationTypeReviewApproved(String entity, String name) {
    return '$entity \'$name\' has been approved';
  }

  @override
  String notificationTypeReviewRejected(
    String entity,
    String name,
    String reason,
  ) {
    return '$entity \'$name\' was rejected: $reason';
  }

  @override
  String get notificationTypeSystemTitle => 'System Notice';

  @override
  String get hotRank => 'Trending';

  @override
  String hotWatch(int count) {
    return '$count views';
  }

  @override
  String get likePost => 'Like';

  @override
  String get dislikePost => 'Dislike';

  @override
  String get verified => 'Verified';

  @override
  String get unverified => 'Unverified';

  @override
  String get dateJustNow => 'just now';

  @override
  String dateMinutesAgo(int minutes) {
    return '$minutes min ago';
  }

  @override
  String dateHoursAgo(int hours) {
    return '$hours hr ago';
  }

  @override
  String dateDaysAgo(int days) {
    return '$days days ago';
  }

  @override
  String get dateYesterday => 'yesterday';

  @override
  String get privacyPolicy => 'Privacy Policy';

  @override
  String get termsOfService => 'Terms of Service';

  @override
  String get settingsTitle => 'Settings';

  @override
  String get settingsLanguage => 'Language';

  @override
  String get settingsLanguageTitle => 'Language Settings';

  @override
  String successUploadImages(int count) {
    return 'Successfully uploaded $count images';
  }

  @override
  String get errorGeneral => 'Operation failed, try again later';

  @override
  String get errorNetworkTimeout => 'Connection timed out';

  @override
  String get errorNetworkFailed => 'Network connection failed';

  @override
  String get errorRequestCancelled => 'Request cancelled';

  @override
  String get errorFileUnsupported =>
      'Unsupported file type (jpg, png, gif, webp only)';

  @override
  String get errorFileNotFound => 'File not found';

  @override
  String get errorFileUploadFailed => 'File upload failed';

  @override
  String get errorAvatarUploadFailed => 'Avatar upload failed';

  @override
  String get errorServerError => 'Server error, try again later';

  @override
  String get errorMessage_k1001 => 'Invalid request format';

  @override
  String get errorMessage_k2001 => 'User not found';

  @override
  String get errorMessage_k2002 => 'Account already exists';

  @override
  String get errorMessage_k2003 => 'User not found or wrong password';

  @override
  String get errorMessage_k2004 => 'Account not activated or disabled';

  @override
  String get errorMessage_k3001 => 'Invalid or expired verification code';

  @override
  String get errorMessage_k3002 => 'Registration session expired';

  @override
  String get errorMessage_k3003 => 'Invalid or expired verification code';

  @override
  String get errorMessage_k4001 => 'Insufficient permissions';

  @override
  String get errorMessage_k4002 => 'Invalid or expired token';

  @override
  String get errorMessage_k5001 => 'Post not found';

  @override
  String get errorMessage_k5002 => 'Comment not found';

  @override
  String get errorMessage_k6001 => 'Operation failed';

  @override
  String get errorMessage_k6002 => 'Cache operation failed';

  @override
  String get errorMessage_k6003 => 'External service call failed';

  @override
  String get errorMessage_k7001 => 'Follow failed';

  @override
  String get errorMessage_k7002 => 'Unfollow failed';

  @override
  String get errorMessage_k7003 => 'Block failed';

  @override
  String get errorMessage_k7004 => 'Unblock failed';

  @override
  String get errorMessage_k8001 => 'Unsupported file type';

  @override
  String get errorMessage_k8002 => 'File size exceeded';

  @override
  String get errorMessage_k9001 => 'Content review failed';

  @override
  String get errorMessage_k10001 => 'OAuth provider not supported';

  @override
  String get oauthGithub => 'GitHub';

  @override
  String get oauthGoogle => 'Google';

  @override
  String get oauthWeixin => 'WeChat';

  @override
  String get oauthOurs => 'Campus Account';

  @override
  String get oauthOtherMethods => 'Other Login Methods';

  @override
  String get oauthBindTitle => 'Link Third-party Account';

  @override
  String get oauthBindSuccess => 'Linked successfully';

  @override
  String get oauthBindFailed => 'Linking failed';

  @override
  String get oauthUnbind => 'Unlink';

  @override
  String get oauthUnbindConfirm => 'Unlink this third-party account?';

  @override
  String get oauthGoBind => 'Link';

  @override
  String get oauthNotBound => 'Not linked';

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
  String get validatorAccountRequired => 'Please enter your account';

  @override
  String get validatorPasswordRequired => 'Please enter your password';

  @override
  String get validatorCodeRequired => 'Please enter verification code';

  @override
  String get validatorNameRequired => 'Please enter a display name';

  @override
  String validatorNameTooLong(int max) {
    return 'Name cannot exceed $max characters';
  }

  @override
  String get validatorConfirmPasswordMismatch => 'Passwords don\'t match';

  @override
  String get validatorPasswordWeak =>
      'At least 6 chars with uppercase, lowercase & digit';

  @override
  String get validatorEmailInvalid => 'Please enter a valid email address';

  @override
  String get oauthWebViewCantReceive =>
      'Cannot receive login callback, please retry';

  @override
  String get oauthWebViewCantOpenBrowser =>
      'Cannot open system browser, check settings';

  @override
  String get oauthWebViewCantInitiate =>
      'Cannot initiate third-party auth, try later';

  @override
  String get oauthWebViewLoginFailed => 'Login failed, missing token';

  @override
  String get oauthWebViewOpenBrowser => 'Opening system browser';

  @override
  String get oauthWebViewAuthorizeInBrowser =>
      'Complete authorization in browser';

  @override
  String get oauthWebViewAutoReturn =>
      'Will return to LightHub after completion';

  @override
  String get oauthWebViewOpening => 'Opening';

  @override
  String get oauthWebViewReopen => 'Reopen';

  @override
  String oauthBindProvider(String provider) {
    return 'Link $provider';
  }

  @override
  String oauthLoginProvider(String provider) {
    return '$provider Login';
  }

  @override
  String get verifyCodeSentContinue => 'Code sent, continue resetting password';

  @override
  String get loginFailedCheckAccount =>
      'Login failed, check account and password';

  @override
  String get loginFailedCheckCode => 'Login failed, check verification code';

  @override
  String get displayName => 'Display Name';

  @override
  String get uploadingImages => 'Uploading images';

  @override
  String postWatchCount(int count) {
    return '$count views';
  }

  @override
  String get commentBindingSuccess => 'Linked successfully';

  @override
  String get commentBindingSuccessRefreshFailed =>
      'Linked, but profile refresh failed';

  @override
  String get postEditTitle => 'Edit Post';

  @override
  String get postDeleteTitle => 'Delete Post';

  @override
  String get postSelectTag => 'Select Tag';

  @override
  String get postTagAdminPreset => 'Tags are preset by admin and optional.';

  @override
  String get postEmptyCommentCTA =>
      'Share your thoughts, be the first to comment.';

  @override
  String postCommentCount(int count) {
    return '$count Comments';
  }

  @override
  String get passwordResetSuccess => 'Password reset, please log in again';

  @override
  String get registerComplete => 'Registration complete, please log in';

  @override
  String get goBack => 'Go back';

  @override
  String codeSentToAccount(String account) {
    return 'Code sent to $account';
  }

  @override
  String get codeMinLength => 'Code must be at least 4 characters';

  @override
  String get regenerateInstructions => 'Get reset instructions again';

  @override
  String get passwordNewPlaceholder => 'New password';

  @override
  String get passwordRequirementHint =>
      'Password, at least 6 chars with upper, lower & digit';

  @override
  String get authAgreeToTermsPrefix => 'I have read and agree to the';

  @override
  String get authAnd => 'and';

  @override
  String get authMustAgreeTerms =>
      'Please read and agree to the Terms of Service and Privacy Policy';

  @override
  String get noTagAvailable => 'No tags available';

  @override
  String get enterTagPage => 'Enter Tag Page';

  @override
  String get chooseTagHint => 'Choose a tag to view posts.';

  @override
  String get unnamedTag => 'Unnamed tag';

  @override
  String get waitFirstPoster =>
      'Wait for the first person to post, or refresh later.';

  @override
  String get tryDifferentKeyword =>
      'Try a different keyword, or clear search to go home.';

  @override
  String get refreshingPosts => 'Refreshing posts...';

  @override
  String get searching => 'Searching...';

  @override
  String get loadingFailed => 'Loading failed';

  @override
  String get hotListEmpty => 'Hot list is empty';

  @override
  String get hotListEmptyDesc =>
      'Hot posts will appear here when things pick up.';

  @override
  String get validatorCodeRequiredToken =>
      'Please enter verification code or token';

  @override
  String validatorAccountTooLong(int max) {
    return 'Account cannot exceed $max characters';
  }

  @override
  String get validatorEmailOrPhoneRequired =>
      'Please enter a valid email or phone number';

  @override
  String get validatorPasswordMinLength =>
      'Password must be at least 6 characters';

  @override
  String get reply => 'Reply';

  @override
  String get editPostAction => 'Edit';

  @override
  String get deletePostAction => 'Delete';

  @override
  String get share => 'Share';

  @override
  String get myProfile => 'My Profile';

  @override
  String get nextExit => 'Press again to exit the app';

  @override
  String get anonymousUser => 'Anonymous';

  @override
  String get postUnnamed => 'Untitled Post';

  @override
  String get postNoContent => 'This post has no content.';

  @override
  String get postNoContentDesc => 'This post doesn\'t have a description.';

  @override
  String get postNoDescription => 'This post doesn\'t have a description yet.';

  @override
  String get postDetailNotFound => 'Post detail not found';

  @override
  String get postDataEmpty => 'Post data is empty';

  @override
  String postCommentTooLong(int max) {
    return 'Comment cannot exceed $max characters';
  }

  @override
  String get postUpdated => 'Post updated';

  @override
  String get replyComment => 'Reply to Comment';

  @override
  String get replyHint => 'Enter your reply';

  @override
  String get replySent => 'Reply sent';

  @override
  String get editCommentTitle => 'Edit Comment';

  @override
  String get editCommentHint => 'Update comment content';

  @override
  String get commentUpdated => 'Comment updated';

  @override
  String get commentDeleteConfirm => 'Delete this comment?';

  @override
  String get commentDeleted => 'Comment deleted';

  @override
  String get shareFailed => 'Share failed, please try again later';

  @override
  String get shareImageFailed => 'Failed to forward image, try again later';

  @override
  String get noPhotoPermission =>
      'No photo library permission, cannot save image';

  @override
  String get imageSaveFailed => 'Failed to save image, try again later';

  @override
  String get imageActions => 'Image Actions';

  @override
  String imageCurrentPosition(int current, int total) {
    return 'Image: $current / $total';
  }

  @override
  String get saveImageAction => 'Save Image';

  @override
  String get forwardImage => 'Forward Image';

  @override
  String get forwardImageTitle => 'Forward Image';

  @override
  String blockConfirmMessage(String name) {
    return 'Block $name? You will no longer see their posts.';
  }

  @override
  String get blockSuccess => 'User has been blocked';

  @override
  String get tagUnavailableTitle => 'Tag Unavailable';

  @override
  String get tagNotFoundDesc => 'Tag not found.';

  @override
  String get tagGoHome => 'Go Home';

  @override
  String get tagSearchPlaceholder => 'Search posts under this tag';

  @override
  String get tagNoPostsDesc =>
      'Posts will appear here once students share more content.';

  @override
  String get tagNoSearchResultsDesc => 'Try a different keyword.';

  @override
  String get tagRefreshingPosts => 'Refreshing posts...';

  @override
  String get tagSearching => 'Searching...';

  @override
  String get homeNoSearchResults => 'No matching posts found';

  @override
  String get captchaFailed => 'Failed to get verification, please retry';

  @override
  String get captchaVerifyFailed => 'Verification failed, please retry';

  @override
  String get captchaComplete => 'Please complete the verification';

  @override
  String get captchaDragSlider => 'Drag the slider to align the puzzle';

  @override
  String get captchaDragComplete => 'Drag the slider to complete the puzzle';

  @override
  String get captchaRefreshLabel => 'Refresh';

  @override
  String get passwordChanged => 'Password changed successfully';

  @override
  String get currentPasswordPlaceholder => 'Current password';

  @override
  String get enterCurrentPassword => 'Please enter your current password';

  @override
  String get newPasswordPlaceholder => 'New password, at least 6 characters';

  @override
  String get enterNewPassword => 'Please enter a new password';

  @override
  String passwordMinLength(int min) {
    return 'Password must be at least $min characters';
  }

  @override
  String passwordMaxLength(int max) {
    return 'Password cannot exceed $max characters';
  }

  @override
  String get confirmPasswordPlaceholder => 'Confirm new password';

  @override
  String get passwordsMismatch => 'Passwords do not match';

  @override
  String get profileBioPlaceholder => 'Bio';

  @override
  String profileBioTooLong(int max) {
    return 'Bio cannot exceed $max characters';
  }

  @override
  String get profileNotSet => 'Not set';

  @override
  String get profileConfirmLogout => 'Confirm logout?';

  @override
  String get profileConfirmLogoutDesc =>
      'Logging out will clear your current session and you may need to log in again.';

  @override
  String get profileUnfollowLabel => 'Unfollow';

  @override
  String get profileUnblockLabel => 'Unblock';

  @override
  String get profileFollowingEmptyDesc =>
      'Discover and follow users you\'re interested in';

  @override
  String get profileBlockListEmptyDesc => 'Your block list is empty';

  @override
  String get profileLoadFailed => 'Failed to load profile';

  @override
  String get userInfoLoadFailed => 'Failed to load user info';

  @override
  String get bindingTitle => 'Third-party Bindings';

  @override
  String get bindingSubtitle =>
      'Link your account with third-party platforms for quick login';

  @override
  String get bindingFirstWarning =>
      'Please bind an email or phone number before unlinking';

  @override
  String bindingUnbindCheckTitle(String provider) {
    return 'Unlink $provider';
  }

  @override
  String get bindingUnbindCheckDesc =>
      'Please complete email or phone verification before unlinking.';

  @override
  String get bindingContinue => 'Continue';

  @override
  String bindingUnboundSuccess(String provider) {
    return '$provider has been unlinked';
  }

  @override
  String get bindingBound => 'Linked';

  @override
  String get bindingUnbind => 'Unlink';

  @override
  String get bindingGoBind => 'Link';

  @override
  String get bindingEmailTab => 'Email';

  @override
  String get bindingPhoneTab => 'Phone';

  @override
  String get bindingCodeSent => 'Verification code sent';

  @override
  String get bindingEnterCode => 'Please enter the verification code';

  @override
  String bindingUnbindTitle(String provider) {
    return 'Unlink $provider';
  }

  @override
  String get bindingUnbindDesc =>
      'Select email or phone to receive the verification code. Unlink will take effect after verification.';

  @override
  String get bindingSendCode => 'Send';

  @override
  String get bindingSending => 'Sending';

  @override
  String get bindingConfirmUnbind => 'Confirm Unlink';

  @override
  String get bindingUnbinding => 'Unlinking...';

  @override
  String codeResendAfterSeconds(int seconds) {
    return '${seconds}s to resend';
  }

  @override
  String get pushNotificationChannelName => 'LightHub Notifications';

  @override
  String get pushNotificationChannelDesc =>
      'For comment replies, trending updates, and system notifications';

  @override
  String get pushTokenUpdateFailed => 'Push token update failed';

  @override
  String get serviceErrorFollow => 'Follow service response format error';

  @override
  String get serviceErrorNotification => 'Notification response format error';

  @override
  String get serviceErrorComment => 'Comment list response format error';

  @override
  String get serviceErrorUser => 'User service response format error';

  @override
  String get serviceErrorPost => 'Post list response format error';

  @override
  String get detailLoadFailed => 'Failed to load details';

  @override
  String get tokenRefreshIncomplete =>
      'Token refresh failed: server returned incomplete token data';

  @override
  String get changeActionLabel => 'Change';

  @override
  String get editedLabel => 'Edited';

  @override
  String lastUpdatedLabel(String date) {
    return 'Last updated: $date';
  }

  @override
  String get feedbackTitle => 'Feedback';

  @override
  String get feedbackSubtitle => 'Report an issue or suggest an improvement';

  @override
  String get feedbackContentLabel => 'Description';

  @override
  String get feedbackContentPlaceholder => 'Describe the issue you encountered';

  @override
  String get feedbackContentRequired => 'Please describe the issue';

  @override
  String get feedbackContactLabel => 'Contact';

  @override
  String get feedbackContactPlaceholder => 'Phone / Email / QQ, etc.';

  @override
  String get feedbackContactRequired => 'Please provide your contact';

  @override
  String get feedbackImagesLabel => 'Images (optional, up to 6)';

  @override
  String get feedbackAddImage => 'Add image';

  @override
  String get feedbackSubmitting => 'Submitting…';

  @override
  String get feedbackSubmitSuccess =>
      'Feedback submitted. Thanks for your support!';

  @override
  String get feedbackPickImageFailed => 'Failed to pick image, please retry';

  @override
  String get feedbackImageTooMany => 'Up to 6 images';

  @override
  String get profileAppSettings => 'App Settings';

  @override
  String get permissionSettingsTitle => 'Permissions';

  @override
  String get permissionSettingsEntryDesc =>
      'Review system permissions requested by the app';

  @override
  String get permissionSettingsIntro =>
      'LightHub only requests permissions when you use related features. The list may differ by system; check the status here or change it anytime in system settings.';

  @override
  String get permissionSectionTitle => 'System Permissions';

  @override
  String permissionSummary(int granted, int total) {
    return '$granted of $total enabled';
  }

  @override
  String get permissionNotificationsTitle => 'Notifications';

  @override
  String get permissionNotificationsDesc =>
      'Receive comment replies, trending alerts, and system messages';

  @override
  String get permissionCameraTitle => 'Camera';

  @override
  String get permissionCameraDesc => 'Take profile and post photos';

  @override
  String get permissionCameraNeeded =>
      'Camera access is off. Enable it in system settings';

  @override
  String get permissionPhotosTitle => 'Photos';

  @override
  String get permissionPhotosDesc =>
      'Choose images from your library or save post images';

  @override
  String get permissionStatusGranted => 'Enabled';

  @override
  String get permissionStatusLimited => 'Limited';

  @override
  String get permissionStatusDenied => 'Off';

  @override
  String get permissionStatusPermanentlyDenied => 'Blocked';

  @override
  String get permissionStatusRestricted => 'Restricted';

  @override
  String get permissionOpenSettings => 'Open System Settings';

  @override
  String get permissionSettingsHint =>
      'If the system no longer shows a prompt, enable the permission manually in system settings.';

  @override
  String get permissionManageDialogTitle => 'Manage in System Settings';

  @override
  String get permissionManageDialogMessage =>
      'To enable, disable, or adjust this permission, please use system settings.';

  @override
  String get permissionGrantedToast => 'Permission enabled';

  @override
  String get permissionRequestDenied =>
      'Permission not granted. You can try again later';

  @override
  String get permissionRequestFailed =>
      'Could not request permission. Please try again later';

  @override
  String get permissionUnsupportedTitle =>
      'Permission management isn\'t available on this platform';

  @override
  String get permissionUnsupportedDesc =>
      'Manage app permissions on an iOS or Android device.';

  @override
  String get permissionLoadFailed => 'Could not load permission status';

  @override
  String get permissionLoadFailedDesc => 'Please try again later';

  @override
  String courseCommentsCount(int count) {
    return '$count reviews';
  }

  @override
  String get courseCommentsDistribution => 'Rating distribution';

  @override
  String get courseCommentsAllTeachers =>
      'Includes approved reviews for all teachers of this course';

  @override
  String get courseCommentsEmpty => 'No courses with approved reviews found.';

  @override
  String get appVersionTitle => 'App Version';

  @override
  String appVersionCheckSubtitle(String version) {
    return 'Version $version · Tap to check for updates';
  }

  @override
  String appVersionCurrentSubtitle(String version) {
    return 'Version $version';
  }

  @override
  String get appUpdateChecking => 'Checking for updates…';

  @override
  String appUpdateAvailableTitle(String version) {
    return 'Update Available ($version)';
  }

  @override
  String get appUpdateNoNotes =>
      'This release includes improvements and bug fixes.';

  @override
  String get appUpdateDownload => 'Download';

  @override
  String get appUpdateLater => 'Later';

  @override
  String get appUpdateIgnoreVersion => 'Ignore This Version';

  @override
  String get appUpdateUpToDate => 'You\'re already on the latest version';

  @override
  String get appUpdateCheckFailed =>
      'Failed to check for updates. Please try again later.';

  @override
  String get appUpdateOpenDownloadFailed =>
      'Could not open the download link. Please try again later.';

  @override
  String get appUpdateDownloadOpened => 'Opened download link in browser';

  @override
  String get settingsLiquidGlass => 'Liquid Glass';

  @override
  String get settingsLiquidGlassDesc => 'Use refracting Liquid Glass surfaces';

  @override
  String get settingsLiquidGlassUnsupported =>
      'Unavailable on this device or contrast setting; frosted glass is used';

  @override
  String get authSendingCode => 'Sending...';

  @override
  String get authLoginVerifyTitle => 'Enter Code';
}
