// ignore: unused_import
import 'package:intl/intl.dart' as intl;

import 'app_localizations.dart';

// ignore_for_file: type=lint

/// The translations for Russian (`ru`).
class AppLocalizationsRu extends AppLocalizations {
  AppLocalizationsRu([String locale = 'ru']) : super(locale);

  @override
  String get toggleSidebar => 'Показать или скрыть боковую панель';

  @override
  String get appTitle => 'ЛайтХаб';

  @override
  String get appSlogan => 'Кампусный маркет';

  @override
  String get followSystem => 'Как в системе';

  @override
  String get cancel => 'Отмена';

  @override
  String get ok => 'ОК';

  @override
  String get confirm => 'Подтвердить';

  @override
  String get retry => 'Повторить';

  @override
  String get reload => 'Обновить';

  @override
  String get save => 'Сохранить';

  @override
  String get delete => 'Удалить';

  @override
  String get edit => 'Править';

  @override
  String get search => 'Поиск';

  @override
  String get submit => 'Отправить';

  @override
  String get back => 'Назад';

  @override
  String get close => 'Закрыть';

  @override
  String get done => 'Готово';

  @override
  String get next => 'Далее';

  @override
  String get yes => 'Да';

  @override
  String get no => 'Нет';

  @override
  String get themeLight => 'Светлая';

  @override
  String get themeDark => 'Тёмная';

  @override
  String get themeSystem => 'Как в системе';

  @override
  String get themeMode => 'Тема';

  @override
  String get themeSubtitle => 'Светлая, тёмная или как в системе';

  @override
  String get themeHint => 'Нажмите для смены темы';

  @override
  String get appearanceModeTitle => 'Выбор темы';

  @override
  String get tabHome => 'Главная';

  @override
  String get tabHot => 'Популярное';

  @override
  String get homeTabLatest => 'Новое';

  @override
  String get tabNotifications => 'Уведомления';

  @override
  String get tabProfile => 'Профиль';

  @override
  String get tabTeacherComments => 'Courses';

  @override
  String get teacherCommentsTitle => 'Отзывы о курсах';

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
  String get authLogin => 'Войти';

  @override
  String get authRegister => 'Регистрация';

  @override
  String get authForgotPassword => 'Забыли пароль';

  @override
  String get authResetPassword => 'Сброс пароля';

  @override
  String get authChangePassword => 'Сменить пароль';

  @override
  String get authLogout => 'Выйти';

  @override
  String get authLogoutDesc => 'Завершить сеанс';

  @override
  String get authAccount => 'Аккаунт';

  @override
  String get authPassword => 'Пароль';

  @override
  String get authVerificationCode => 'Код';

  @override
  String get authSendCode => 'Отправить код';

  @override
  String get authAccountPlaceholder => 'Email или телефон';

  @override
  String get authPasswordPlaceholder => 'Введите пароль';

  @override
  String get authCodePlaceholder => '6-значный код';

  @override
  String get authNamePlaceholder => 'Введите имя';

  @override
  String get authAccountHint => 'Email или телефон';

  @override
  String get authNewPassword => 'Новый пароль';

  @override
  String get authOldPassword => 'Текущий пароль';

  @override
  String get authConfirmPassword => 'Подтвердите пароль';

  @override
  String get authPasswordRequirement =>
      'Минимум 6 символов с заглавными, строчными и цифрами';

  @override
  String get authCodeLogin => 'Вход по коду';

  @override
  String get authPasswordLogin => 'Вход по паролю';

  @override
  String get authAlreadyHaveAccount => 'Уже есть аккаунт?';

  @override
  String get authNoAccount => 'Нет аккаунта?';

  @override
  String get authForgotPasswordPrompt => 'Забыли пароль?';

  @override
  String get authSendCodeSuccess => 'Код отправлен';

  @override
  String get authSendCodeFailed => 'Не удалось отправить код';

  @override
  String get authLoginSuccess => 'Вход выполнен';

  @override
  String get authLoginFailed => 'Ошибка входа';

  @override
  String get authRegisterSuccess => 'Регистрация успешна';

  @override
  String get authRegisterFailed => 'Ошибка регистрации';

  @override
  String get authResetFailed => 'Ошибка сброса пароля';

  @override
  String get authChangePasswordFailed => 'Ошибка смены пароля';

  @override
  String get authVerifyFailed => 'Ошибка проверки';

  @override
  String get authUsernameOrPasswordWrong => 'Неверное имя или пароль';

  @override
  String get authRegisterVerifyTitle => 'Подтверждение регистрации';

  @override
  String get authRegisterVerifyHint => 'Введите код из письма';

  @override
  String get authSelectAvatar => 'Выбрать аватар';

  @override
  String get authRandomAvatar => 'Случайный';

  @override
  String get authPickFromGallery => 'Из галереи';

  @override
  String get authTakePhoto => 'Сделать фото';

  @override
  String get authResendCode => 'Отправить повторно';

  @override
  String get profileInfo => 'Информация';

  @override
  String get profileSecurity => 'Безопасность';

  @override
  String get profileSocial => 'Социальное';

  @override
  String get profileBindings => 'Привязки';

  @override
  String get profileNickname => 'Ник';

  @override
  String get profileBio => 'О себе';

  @override
  String get profileEmail => 'Email';

  @override
  String get profilePhone => 'Телефон';

  @override
  String get profileEmailVerified => 'Подтверждено';

  @override
  String get profileEmailNotVerified => 'Не подтверждено';

  @override
  String get profileVerifyEmail => 'Подтвердить';

  @override
  String get profileVerifyEmailTitle => 'Подтверждение email';

  @override
  String get profileEnterCode => 'Введите код';

  @override
  String get profileEnterCodeHint => 'Введите полученный код';

  @override
  String get profileConfirmVerify => 'Подтвердить';

  @override
  String get profileNotLoggedIn => 'Не выполнен вход';

  @override
  String get profileNotLoggedInDesc => 'Войдите для просмотра профиля.';

  @override
  String get profileGoLogin => 'Войти';

  @override
  String get profileEditProfile => 'Редактировать';

  @override
  String get profileSaveChanges => 'Сохранить';

  @override
  String get profileSaving => 'Сохранение...';

  @override
  String get profileUpdated => 'Профиль обновлён';

  @override
  String get profileUpdateFailed => 'Ошибка сохранения';

  @override
  String get profileNoNickname => 'Ник не задан';

  @override
  String get profileNoBio => 'Нет описания';

  @override
  String get profileNoEmail => 'Не привязан';

  @override
  String get profileClickToChangeAvatar => 'Нажмите для смены аватара';

  @override
  String get profileChangePasswordTitle => 'Сменить пароль';

  @override
  String get profileChangePasswordDesc => 'Обновить пароль';

  @override
  String get profileFollowBlock => 'Подписки и блокировка';

  @override
  String get profileFollowBlockDesc => 'Управление подписками';

  @override
  String get profileAbout => 'О приложении';

  @override
  String get profileTerms => 'Условия использования';

  @override
  String get profileTermsDesc => 'Ознакомиться с правилами';

  @override
  String get profilePrivacy => 'Политика конфиденциальности';

  @override
  String get profilePrivacyDesc => 'Как мы защищаем ваши данные';

  @override
  String get legalOpenInBrowser => 'Открыть в браузере';

  @override
  String get profileDisplaySettings => 'Настройки отображения';

  @override
  String get profileManageSocialDesc => 'Управление привязками';

  @override
  String get profileNavTitle => 'Профиль';

  @override
  String get profilePublicProfile => 'Профиль';

  @override
  String get profileUnknownDate => 'Неизвестно';

  @override
  String get profileEmailVerifySuccess => 'Email подтверждён';

  @override
  String get profileSubmitting => 'Отправка...';

  @override
  String get profileLogoutDesc => 'Завершить сеанс';

  @override
  String get profileFollowers => 'Подписчики';

  @override
  String get profileFollowing => 'Подписки';

  @override
  String get profileFollow => 'Подписаться';

  @override
  String get profileUnfollow => 'В подписках';

  @override
  String get profileBlock => 'Заблокировать';

  @override
  String get profileUnblock => 'Заблокирован';

  @override
  String get profileThisIsYou => 'Это вы';

  @override
  String get profileManageMyProfile => 'Управление профилем';

  @override
  String get profileJoinDate => 'Дата регистрации';

  @override
  String get profileOwnerLowkey => 'Пользователь ещё не написал о себе.';

  @override
  String get profileRecentPosts => 'Недавние посты';

  @override
  String get profileRecentPostsSubtitle =>
      'Посмотрите, чем поделился этот студент.';

  @override
  String get profileNoPublicPosts => 'Нет публичных постов';

  @override
  String get profileNoFollows => 'Нет подписок';

  @override
  String get profileReachedEnd => 'Вы достигли конца';

  @override
  String get postCreate => 'Публикация';

  @override
  String get postCreatePublishing => 'Публикация...';

  @override
  String get postCreatePublish => 'Опубликовать';

  @override
  String get postCreateTitle => 'Заголовок';

  @override
  String get postCreateTitleEmpty => 'Введите заголовок';

  @override
  String postCreateTitleTooLong(int max) {
    return 'Заголовок не должен превышать $max симв.';
  }

  @override
  String get postCreateContent => 'Что происходит?';

  @override
  String get postCreateContentEmpty => 'Введите текст или добавьте изображение';

  @override
  String postCreateContentTooLong(int max) {
    return 'Содержимое не должно превышать $max симв.';
  }

  @override
  String get postCreateImages => 'Изображения';

  @override
  String get postCreateAddImages => 'Добавить фото';

  @override
  String get postCreateNoImages => 'Нет изображений';

  @override
  String get postCreateTag => 'Тег';

  @override
  String get postCreateNoTag => 'Без тега';

  @override
  String get postCreated => 'Опубликовано';

  @override
  String get postCreateFailed => 'Ошибка публикации';

  @override
  String get postUploading => 'Загрузка...';

  @override
  String get postImagesUploadFailed => 'Ошибка загрузки';

  @override
  String get postDetail => 'Детали';

  @override
  String get postDetailTitle => 'Детали поста';

  @override
  String get postNotFound => 'Пост не найден';

  @override
  String get postDeleted => 'Пост удалён';

  @override
  String get postDeleteConfirm => 'Удалить этот пост?';

  @override
  String get postEdit => 'Редактировать';

  @override
  String get postNoComments => 'Нет комментариев';

  @override
  String get postWriteComment => 'Написать комментарий...';

  @override
  String get postCommentSent => 'Комментарий отправлен';

  @override
  String get postCommentFailed => 'Ошибка отправки';

  @override
  String get postShareTitle => 'Пост из LightHub';

  @override
  String postShareText(String name, String title) {
    return 'Пост $name: $title';
  }

  @override
  String get postCommentSortNewest => 'Новые';

  @override
  String get postCommentSortOldest => 'Старые';

  @override
  String get postCommentSortHot => 'Популярные';

  @override
  String get postLoadMore => 'Загрузить ещё';

  @override
  String get postLoading => 'Загрузка...';

  @override
  String get postUserNotFound => 'Пользователь не найден';

  @override
  String get postPleaseLogin => 'Войдите в систему';

  @override
  String get postImageSaveSuccess => 'Изображение сохранено';

  @override
  String get postImageSaveFailed => 'Ошибка сохранения';

  @override
  String get postTagTitle => 'Теги';

  @override
  String get postTagEmpty => 'Нет постов с этим тегом';

  @override
  String get homeSearchPlaceholder => 'Поиск постов, тем, пользователей';

  @override
  String get homeEmpty => 'Нет постов';

  @override
  String get homeHotEmpty => 'Нет популярных постов';

  @override
  String get notificationTitle => 'Уведомления';

  @override
  String get notificationEmpty => 'Нет уведомлений';

  @override
  String get notificationPushSettings => 'Push-уведомления';

  @override
  String get notificationEmail => 'Email-уведомления';

  @override
  String get notificationEmailDesc => 'Получать уведомления по email';

  @override
  String get notificationCommentPush => 'Ответы на комментарии';

  @override
  String get notificationCommentPushDesc => 'Пуш при ответах';

  @override
  String get notificationHotListPush => 'Ежедневный топ';

  @override
  String get notificationHotListPushDesc => 'Получать топ постов каждое утро';

  @override
  String get notificationSaving => 'Сохранение...';

  @override
  String get notificationSaveSettings => 'Сохранить';

  @override
  String get notificationSaved => 'Сохранено';

  @override
  String get notificationSaveFailed => 'Ошибка сохранения';

  @override
  String get notificationTypeCommentReplyTitle => 'Ответ';

  @override
  String notificationTypeCommentReplyContent(
    String commenterName,
    String bodySnippet,
  ) {
    return '$commenterName ответил(а) вам: $bodySnippet';
  }

  @override
  String get notificationTypePostReplyTitle => 'Новый комментарий';

  @override
  String notificationTypePostReplyContent(
    String commenterName,
    String bodySnippet,
  ) {
    return '$commenterName прокомментировал(а) ваш пост: $bodySnippet';
  }

  @override
  String get notificationTypeHotListTitle => '🔥 Горячее сегодня';

  @override
  String get notificationTypeHotListHeader => 'Смотрите, что все обсуждают:';

  @override
  String get notificationTypeReviewTitle => 'Результат проверки';

  @override
  String get notificationTypeReviewEntityPost => 'ваш пост';

  @override
  String get notificationTypeReviewEntityComment => 'ваш комментарий';

  @override
  String get notificationTypeReviewEntityTeacherComment =>
      'ваш отзыв о преподавателе';

  @override
  String notificationTypeReviewApproved(String entity, String name) {
    return '$entity \'$name\' одобрен(а)';
  }

  @override
  String notificationTypeReviewRejected(
    String entity,
    String name,
    String reason,
  ) {
    return '$entity \'$name\' отклонён(а): $reason';
  }

  @override
  String get notificationTypeSystemTitle => 'Системное уведомление';

  @override
  String get hotRank => 'Популярное';

  @override
  String hotWatch(int count) {
    return '$count просмотров';
  }

  @override
  String get likePost => 'Нравится';

  @override
  String get dislikePost => 'Не нравится';

  @override
  String get verified => 'Подтверждено';

  @override
  String get unverified => 'Не подтверждено';

  @override
  String get dateJustNow => 'только что';

  @override
  String dateMinutesAgo(int minutes) {
    return '$minutes мин. назад';
  }

  @override
  String dateHoursAgo(int hours) {
    return '$hours ч. назад';
  }

  @override
  String dateDaysAgo(int days) {
    return '$days дн. назад';
  }

  @override
  String get dateYesterday => 'вчера';

  @override
  String get privacyPolicy => 'Конфиденциальность';

  @override
  String get termsOfService => 'Условия использования';

  @override
  String get settingsTitle => 'Настройки';

  @override
  String get settingsLanguage => 'Язык';

  @override
  String get settingsLanguageTitle => 'Настройки языка';

  @override
  String successUploadImages(int count) {
    return 'Загружено $count изображений';
  }

  @override
  String get errorGeneral => 'Ошибка операции';

  @override
  String get errorNetworkTimeout => 'Таймаут соединения';

  @override
  String get errorNetworkFailed => 'Ошибка сети';

  @override
  String get errorRequestCancelled => 'Запрос отменён';

  @override
  String get errorFileUnsupported => 'Неподдерживаемый формат';

  @override
  String get errorFileNotFound => 'Файл не найден';

  @override
  String get errorFileUploadFailed => 'Ошибка загрузки файла';

  @override
  String get errorAvatarUploadFailed => 'Ошибка загрузки аватара';

  @override
  String get errorServerError => 'Ошибка сервера';

  @override
  String get errorMessage_k1001 => 'Неверный формат запроса';

  @override
  String get errorMessage_k2001 => 'Пользователь не найден';

  @override
  String get errorMessage_k2002 => 'Аккаунт уже существует';

  @override
  String get errorMessage_k2003 => 'Неверный логин или пароль';

  @override
  String get errorMessage_k2004 => 'Аккаунт отключён';

  @override
  String get errorMessage_k3001 => 'Неверный или истёкший код';

  @override
  String get errorMessage_k3002 => 'Сессия регистрации истекла';

  @override
  String get errorMessage_k3003 => 'Неверный или истёкший код';

  @override
  String get errorMessage_k4001 => 'Недостаточно прав';

  @override
  String get errorMessage_k4002 => 'Неверный или истёкший токен';

  @override
  String get errorMessage_k5001 => 'Пост не найден';

  @override
  String get errorMessage_k5002 => 'Комментарий не найден';

  @override
  String get errorMessage_k6001 => 'Ошибка операции';

  @override
  String get errorMessage_k6002 => 'Ошибка кэша';

  @override
  String get errorMessage_k6003 => 'Ошибка внешнего сервиса';

  @override
  String get errorMessage_k7001 => 'Ошибка подписки';

  @override
  String get errorMessage_k7002 => 'Ошибка отписки';

  @override
  String get errorMessage_k7003 => 'Ошибка блокировки';

  @override
  String get errorMessage_k7004 => 'Ошибка разблокировки';

  @override
  String get errorMessage_k8001 => 'Неподдерживаемый формат';

  @override
  String get errorMessage_k8002 => 'Превышен размер файла';

  @override
  String get errorMessage_k9001 => 'Ошибка модерации';

  @override
  String get errorMessage_k10001 => 'Провайдер не поддерживается';

  @override
  String get oauthGithub => 'GitHub';

  @override
  String get oauthGoogle => 'Google';

  @override
  String get oauthWeixin => 'WeChat';

  @override
  String get oauthOurs => 'Кампусный аккаунт';

  @override
  String get oauthOtherMethods => 'Другие способы';

  @override
  String get oauthBindTitle => 'Привязка аккаунта';

  @override
  String get oauthBindSuccess => 'Привязка выполнена';

  @override
  String get oauthBindFailed => 'Ошибка привязки';

  @override
  String get oauthUnbind => 'Отвязать';

  @override
  String get oauthUnbindConfirm => 'Отвязать этот аккаунт?';

  @override
  String get oauthGoBind => 'Привязать';

  @override
  String get oauthNotBound => 'Не привязан';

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
  String get validatorAccountRequired => 'Введите аккаунт';

  @override
  String get validatorPasswordRequired => 'Введите пароль';

  @override
  String get validatorCodeRequired => 'Введите код';

  @override
  String get validatorNameRequired => 'Введите имя';

  @override
  String validatorNameTooLong(int max) {
    return 'Имя не более $max симв.';
  }

  @override
  String get validatorConfirmPasswordMismatch => 'Пароли не совпадают';

  @override
  String get validatorPasswordWeak =>
      'Минимум 6 символов с заглавными, строчными и цифрами';

  @override
  String get validatorEmailInvalid => 'Введите корректный email';

  @override
  String get oauthWebViewCantReceive => 'Не получен ответ';

  @override
  String get oauthWebViewCantOpenBrowser => 'Не удалось открыть браузер';

  @override
  String get oauthWebViewCantInitiate => 'Не удалось начать аутентификацию';

  @override
  String get oauthWebViewLoginFailed => 'Ошибка входа, нет токена';

  @override
  String get oauthWebViewOpenBrowser => 'Открытие браузера';

  @override
  String get oauthWebViewAuthorizeInBrowser =>
      'Завершите авторизацию в браузере';

  @override
  String get oauthWebViewAutoReturn =>
      'Автоматический возврат после завершения';

  @override
  String get oauthWebViewOpening => 'Открытие';

  @override
  String get oauthWebViewReopen => 'Переоткрыть';

  @override
  String oauthBindProvider(String provider) {
    return 'Привязать $provider';
  }

  @override
  String oauthLoginProvider(String provider) {
    return 'Вход через $provider';
  }

  @override
  String get verifyCodeSentContinue => 'Код отправлен, продолжите сброс';

  @override
  String get loginFailedCheckAccount => 'Ошибка входа, проверьте данные';

  @override
  String get loginFailedCheckCode => 'Ошибка входа, проверьте код';

  @override
  String get displayName => 'Имя';

  @override
  String get uploadingImages => 'Загрузка изображений...';

  @override
  String postWatchCount(int count) {
    return '$count просмотров';
  }

  @override
  String get commentBindingSuccess => 'Привязка выполнена';

  @override
  String get commentBindingSuccessRefreshFailed =>
      'Привязка выполнена, но профиль не обновлён';

  @override
  String get postEditTitle => 'Редактировать';

  @override
  String get postDeleteTitle => 'Удалить пост';

  @override
  String get postSelectTag => 'Выбрать тег';

  @override
  String get postTagAdminPreset => 'Теги заданы администратором';

  @override
  String get postEmptyCommentCTA => 'Поделитесь мыслями, будьте первым.';

  @override
  String postCommentCount(int count) {
    return '$count комментариев';
  }

  @override
  String get passwordResetSuccess => 'Пароль сброшен, войдите заново';

  @override
  String get registerComplete => 'Регистрация завершена, войдите';

  @override
  String get goBack => 'Назад';

  @override
  String codeSentToAccount(String account) {
    return 'Код отправлен на $account';
  }

  @override
  String get codeMinLength => 'Код должен быть не менее 4 символов';

  @override
  String get regenerateInstructions => 'Получить инструкцию повторно';

  @override
  String get passwordNewPlaceholder => 'Новый пароль';

  @override
  String get passwordRequirementHint =>
      'Пароль: мин. 6 симв., загл., строчн., цифры';

  @override
  String get authAgreeToTermsPrefix => 'Я прочитал(а) и согласен(на) с';

  @override
  String get authAnd => 'и';

  @override
  String get authMustAgreeTerms =>
      'Пожалуйста, прочитайте и согласитесь с условиями использования и политикой конфиденциальности';

  @override
  String get noTagAvailable => 'Нет доступных тегов';

  @override
  String get enterTagPage => 'Войти на страницу тега';

  @override
  String get chooseTagHint => 'Выберите тег для просмотра постов.';

  @override
  String get unnamedTag => 'Безымянный тег';

  @override
  String get waitFirstPoster => 'Ждите первого поста или обновите позже.';

  @override
  String get tryDifferentKeyword => 'Попробуйте другой запрос';

  @override
  String get refreshingPosts => 'Обновление...';

  @override
  String get searching => 'Поиск...';

  @override
  String get loadingFailed => 'Ошибка загрузки';

  @override
  String get hotListEmpty => 'Список пуст';

  @override
  String get hotListEmptyDesc => 'Популярные посты появятся здесь.';

  @override
  String get validatorCodeRequiredToken => 'Введите код или токен';

  @override
  String validatorAccountTooLong(int max) {
    return 'Аккаунт не более $max симв.';
  }

  @override
  String get validatorEmailOrPhoneRequired => 'Введите email или телефон';

  @override
  String get validatorPasswordMinLength => 'Пароль не менее 6 симв.';

  @override
  String get reply => 'Ответить';

  @override
  String get editPostAction => 'Править';

  @override
  String get deletePostAction => 'Удалить';

  @override
  String get share => 'Поделиться';

  @override
  String get myProfile => 'Мой профиль';

  @override
  String get nextExit => 'Нажмите ещё раз для выхода';

  @override
  String get anonymousUser => 'Аноним';

  @override
  String get postUnnamed => 'Без названия';

  @override
  String get postNoContent => 'У этого поста нет содержания.';

  @override
  String get postNoContentDesc => 'У этого поста нет описания.';

  @override
  String get postNoDescription => 'У этого поста ещё нет описания.';

  @override
  String get postDetailNotFound => 'Детали поста не найдены';

  @override
  String get postDataEmpty => 'Данные поста пусты';

  @override
  String postCommentTooLong(int max) {
    return 'Комментарий не может превышать $max симв.';
  }

  @override
  String get postUpdated => 'Пост обновлён';

  @override
  String get replyComment => 'Ответить на комментарий';

  @override
  String get replyHint => 'Введите ответ';

  @override
  String get replySent => 'Ответ отправлен';

  @override
  String get editCommentTitle => 'Редактировать комментарий';

  @override
  String get editCommentHint => 'Обновить содержание';

  @override
  String get commentUpdated => 'Комментарий обновлён';

  @override
  String get commentDeleteConfirm => 'Удалить этот комментарий?';

  @override
  String get commentDeleted => 'Комментарий удалён';

  @override
  String get shareFailed => 'Не удалось поделиться';

  @override
  String get shareImageFailed => 'Не удалось переслать изображение';

  @override
  String get noPhotoPermission => 'Нет доступа к фото';

  @override
  String get imageSaveFailed => 'Не удалось сохранить изображение';

  @override
  String get imageActions => 'Действия с фото';

  @override
  String imageCurrentPosition(int current, int total) {
    return 'Изображение: $current / $total';
  }

  @override
  String get saveImageAction => 'Сохранить фото';

  @override
  String get forwardImage => 'Переслать фото';

  @override
  String get forwardImageTitle => 'Переслать фото';

  @override
  String blockConfirmMessage(String name) {
    return 'Заблокировать $name? Вы перестанете видеть их посты.';
  }

  @override
  String get blockSuccess => 'Пользователь заблокирован';

  @override
  String get tagUnavailableTitle => 'Тег недоступен';

  @override
  String get tagNotFoundDesc => 'Тег не найден.';

  @override
  String get tagGoHome => 'На главную';

  @override
  String get tagSearchPlaceholder => 'Поиск постов с этим тегом';

  @override
  String get tagNoPostsDesc => 'Посты появятся здесь, когда их добавят.';

  @override
  String get tagNoSearchResultsDesc => 'Попробуйте другое ключевое слово.';

  @override
  String get tagRefreshingPosts => 'Обновление...';

  @override
  String get tagSearching => 'Поиск...';

  @override
  String get homeNoSearchResults => 'Ничего не найдено';

  @override
  String get captchaFailed => 'Ошибка получения капчи';

  @override
  String get captchaVerifyFailed => 'Проверка не пройдена';

  @override
  String get captchaComplete => 'Пожалуйста, пройдите проверку';

  @override
  String get captchaDragSlider => 'Перетащите ползунок для совмещения';

  @override
  String get captchaDragComplete => 'Перетащите ползунок для завершения';

  @override
  String get captchaRefreshLabel => 'Обновить';

  @override
  String get passwordChanged => 'Пароль изменён';

  @override
  String get currentPasswordPlaceholder => 'Текущий пароль';

  @override
  String get enterCurrentPassword => 'Введите текущий пароль';

  @override
  String get newPasswordPlaceholder => 'Новый пароль, не менее 6 симв.';

  @override
  String get enterNewPassword => 'Введите новый пароль';

  @override
  String passwordMinLength(int min) {
    return 'Пароль не менее $min симв.';
  }

  @override
  String passwordMaxLength(int max) {
    return 'Пароль не более $max симв.';
  }

  @override
  String get confirmPasswordPlaceholder => 'Подтвердите новый пароль';

  @override
  String get passwordsMismatch => 'Пароли не совпадают';

  @override
  String get profileBioPlaceholder => 'О себе';

  @override
  String profileBioTooLong(int max) {
    return 'О себе не более $max симв.';
  }

  @override
  String get profileNotSet => 'Не задано';

  @override
  String get profileConfirmLogout => 'Подтвердить выход?';

  @override
  String get profileConfirmLogoutDesc => 'Выход очистит текущую сессию.';

  @override
  String get profileUnfollowLabel => 'Отписаться';

  @override
  String get profileUnblockLabel => 'Разблокировать';

  @override
  String get profileFollowingEmptyDesc =>
      'Найдите и подпишитесь на интересных пользователей';

  @override
  String get profileBlockListEmptyDesc => 'Список блокировки пуст';

  @override
  String get profileLoadFailed => 'Ошибка загрузки профиля';

  @override
  String get userInfoLoadFailed => 'Ошибка загрузки информации';

  @override
  String get bindingTitle => 'Привязки';

  @override
  String get bindingSubtitle => 'Привяжите аккаунт для быстрого входа';

  @override
  String get bindingFirstWarning => 'Сначала привяжите email или телефон';

  @override
  String bindingUnbindCheckTitle(String provider) {
    return 'Отвязать $provider';
  }

  @override
  String get bindingUnbindCheckDesc => 'Подтверждение по email или телефону.';

  @override
  String get bindingContinue => 'Продолжить';

  @override
  String bindingUnboundSuccess(String provider) {
    return '$provider отвязан';
  }

  @override
  String get bindingBound => 'Привязано';

  @override
  String get bindingUnbind => 'Отвязать';

  @override
  String get bindingGoBind => 'Привязать';

  @override
  String get bindingEmailTab => 'Email';

  @override
  String get bindingPhoneTab => 'Телефон';

  @override
  String get bindingCodeSent => 'Код отправлен';

  @override
  String get bindingEnterCode => 'Введите код';

  @override
  String bindingUnbindTitle(String provider) {
    return 'Отвязать $provider';
  }

  @override
  String get bindingUnbindDesc => 'Выберите способ получения кода.';

  @override
  String get bindingSendCode => 'Отправить';

  @override
  String get bindingSending => 'Отправка...';

  @override
  String get bindingConfirmUnbind => 'Подтвердить';

  @override
  String get bindingUnbinding => 'Отвязка...';

  @override
  String codeResendAfterSeconds(int seconds) {
    return '$secondsс до повторной отправки';
  }

  @override
  String get pushNotificationChannelName => 'LightHub Уведомления';

  @override
  String get pushNotificationChannelDesc =>
      'Для ответов, трендов и системных уведомлений';

  @override
  String get pushTokenUpdateFailed => 'Ошибка обновления push-токена';

  @override
  String get serviceErrorFollow => 'Ошибка формата ответа сервиса подписок';

  @override
  String get serviceErrorNotification => 'Ошибка формата ответа уведомлений';

  @override
  String get serviceErrorComment => 'Ошибка формата ответа комментариев';

  @override
  String get serviceErrorUser => 'Ошибка формата ответа сервиса пользователей';

  @override
  String get serviceErrorPost => 'Ошибка формата ответа списка постов';

  @override
  String get detailLoadFailed => 'Ошибка загрузки деталей';

  @override
  String get tokenRefreshIncomplete =>
      'Ошибка обновления токена: неполные данные';

  @override
  String get changeActionLabel => 'Изменить';

  @override
  String get editedLabel => 'Изменено';

  @override
  String lastUpdatedLabel(String date) {
    return 'Обновлено: $date';
  }

  @override
  String get feedbackTitle => 'Обратная связь';

  @override
  String get feedbackSubtitle => 'Сообщите о проблеме или предложите улучшение';

  @override
  String get feedbackContentLabel => 'Описание';

  @override
  String get feedbackContentPlaceholder => 'Опишите возникшую проблему';

  @override
  String get feedbackContentRequired => 'Опишите проблему';

  @override
  String get feedbackContactLabel => 'Контактные данные';

  @override
  String get feedbackContactPlaceholder => 'Телефон / Email / QQ и т. д.';

  @override
  String get feedbackContactRequired => 'Укажите контактные данные';

  @override
  String get feedbackImagesLabel => 'Изображения (необязательно, до 6)';

  @override
  String get feedbackAddImage => 'Добавить изображение';

  @override
  String get feedbackSubmitting => 'Отправка…';

  @override
  String get feedbackSubmitSuccess =>
      'Обратная связь отправлена. Спасибо за вашу поддержку!';

  @override
  String get feedbackPickImageFailed =>
      'Не удалось выбрать изображение, попробуйте еще раз';

  @override
  String get feedbackImageTooMany => 'До 6 изображений';

  @override
  String get profileAppSettings => 'Настройки приложения';

  @override
  String get permissionSettingsTitle => 'Управление разрешениями';

  @override
  String get permissionSettingsEntryDesc =>
      'Просмотр системных разрешений приложения';

  @override
  String get permissionSettingsIntro =>
      'LightHub запрашивает разрешения только при использовании соответствующих функций. На разных системах список может отличаться. Здесь можно проверить статус или изменить его в системных настройках.';

  @override
  String get permissionSectionTitle => 'Системные разрешения';

  @override
  String permissionSummary(int granted, int total) {
    return 'Включено $granted из $total';
  }

  @override
  String get permissionNotificationsTitle => 'Уведомления';

  @override
  String get permissionNotificationsDesc =>
      'Ответы на комментарии, уведомления о популярных постах и системные сообщения';

  @override
  String get permissionCameraTitle => 'Камера';

  @override
  String get permissionCameraDesc => 'Съёмка аватара и изображений для постов';

  @override
  String get permissionCameraNeeded =>
      'Доступ к камере отключён. Включите его в системных настройках';

  @override
  String get permissionPhotosTitle => 'Фотографии';

  @override
  String get permissionPhotosDesc =>
      'Выбор изображений из галереи и сохранение изображений постов';

  @override
  String get permissionStatusGranted => 'Включено';

  @override
  String get permissionStatusLimited => 'Частично';

  @override
  String get permissionStatusDenied => 'Выключено';

  @override
  String get permissionStatusPermanentlyDenied => 'Заблокировано';

  @override
  String get permissionStatusRestricted => 'Ограничено';

  @override
  String get permissionOpenSettings => 'Открыть настройки';

  @override
  String get permissionSettingsHint =>
      'Если система больше не показывает запрос, включите разрешение вручную в настройках.';

  @override
  String get permissionManageDialogTitle => 'Управление в настройках';

  @override
  String get permissionManageDialogMessage =>
      'Чтобы включить, отключить или изменить это разрешение, воспользуйтесь системными настройками.';

  @override
  String get permissionGrantedToast => 'Разрешение включено';

  @override
  String get permissionRequestDenied =>
      'Разрешение не получено. Попробуйте позже';

  @override
  String get permissionRequestFailed =>
      'Не удалось запросить разрешение. Попробуйте позже';

  @override
  String get permissionUnsupportedTitle =>
      'На этой платформе управление разрешениями недоступно';

  @override
  String get permissionUnsupportedDesc =>
      'Управляйте разрешениями приложения на устройстве iOS или Android.';

  @override
  String get permissionLoadFailed => 'Не удалось загрузить статус разрешений';

  @override
  String get permissionLoadFailedDesc => 'Попробуйте позже';

  @override
  String courseCommentsCount(int count) {
    return '$count отзывов';
  }

  @override
  String get courseCommentsDistribution => 'Распределение оценок';

  @override
  String get courseCommentsAllTeachers =>
      'Включены одобренные отзывы обо всех преподавателях курса';

  @override
  String get courseCommentsEmpty => 'Курсы с одобренными отзывами не найдены.';

  @override
  String get appVersionTitle => 'Версия приложения';

  @override
  String appVersionCheckSubtitle(String version) {
    return 'Версия $version · Нажмите, чтобы проверить обновления';
  }

  @override
  String appVersionCurrentSubtitle(String version) {
    return 'Версия $version';
  }

  @override
  String get appUpdateChecking => 'Проверка обновлений…';

  @override
  String appUpdateAvailableTitle(String version) {
    return 'Доступна новая версия ($version)';
  }

  @override
  String get appUpdateNoNotes =>
      'Это обновление включает улучшения и исправления ошибок.';

  @override
  String get appUpdateDownload => 'Скачать';

  @override
  String get appUpdateLater => 'Позже';

  @override
  String get appUpdateIgnoreVersion => 'Пропустить эту версию';

  @override
  String get appUpdateUpToDate => 'У вас установлена последняя версия';

  @override
  String get appUpdateCheckFailed =>
      'Не удалось проверить обновления. Попробуйте позже.';

  @override
  String get appUpdateOpenDownloadFailed =>
      'Не удалось открыть ссылку для скачивания.';

  @override
  String get appUpdateDownloadOpened =>
      'Ссылка для скачивания открыта в браузере';

  @override
  String get settingsLiquidGlass => 'Liquid Glass';

  @override
  String get settingsLiquidGlassDesc =>
      'Использовать преломляющие поверхности Liquid Glass';

  @override
  String get settingsLiquidGlassUnsupported =>
      'Недоступно на этом устройстве или при текущих настройках контрастности; используется матовое стекло';

  @override
  String get authSendingCode => 'Отправка...';

  @override
  String get authLoginVerifyTitle => 'Введите код';
}
