// ignore: unused_import
import 'package:intl/intl.dart' as intl;

import 'app_localizations.dart';

// ignore_for_file: type=lint

/// The translations for French (`fr`).
class AppLocalizationsFr extends AppLocalizations {
  AppLocalizationsFr([String locale = 'fr']) : super(locale);

  @override
  String get toggleSidebar => 'Afficher ou masquer la barre latérale';

  @override
  String get appTitle => 'LightHub';

  @override
  String get appSlogan => 'Marché du campus';

  @override
  String get followSystem => 'Suivre le système';

  @override
  String get cancel => 'Annuler';

  @override
  String get ok => 'OK';

  @override
  String get confirm => 'Confirmer';

  @override
  String get retry => 'Réessayer';

  @override
  String get reload => 'Recharger';

  @override
  String get save => 'Enregistrer';

  @override
  String get delete => 'Supprimer';

  @override
  String get edit => 'Modifier';

  @override
  String get search => 'Rechercher';

  @override
  String get submit => 'Soumettre';

  @override
  String get back => 'Retour';

  @override
  String get close => 'Fermer';

  @override
  String get done => 'Terminé';

  @override
  String get next => 'Suivant';

  @override
  String get yes => 'Oui';

  @override
  String get no => 'Non';

  @override
  String get themeLight => 'Clair';

  @override
  String get themeDark => 'Sombre';

  @override
  String get themeSystem => 'Suivre le système';

  @override
  String get themeMode => 'Thème';

  @override
  String get themeSubtitle => 'Clair, sombre ou suivre le système';

  @override
  String get themeHint => 'Appuyez pour changer';

  @override
  String get appearanceModeTitle => 'Choisir le thème';

  @override
  String get tabHome => 'Accueil';

  @override
  String get tabHot => 'Tendances';

  @override
  String get homeTabLatest => 'Récents';

  @override
  String get tabNotifications => 'Notifications';

  @override
  String get tabProfile => 'Moi';

  @override
  String get tabTeacherComments => 'Courses';

  @override
  String get teacherCommentsTitle => 'Avis sur les cours';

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
  String get authLogin => 'Connexion';

  @override
  String get authRegister => 'Inscription';

  @override
  String get authForgotPassword => 'Mot de passe oublié';

  @override
  String get authResetPassword => 'Réinitialiser';

  @override
  String get authChangePassword => 'Changer le mot de passe';

  @override
  String get authLogout => 'Déconnexion';

  @override
  String get authLogoutDesc => 'Effacer la session';

  @override
  String get authAccount => 'Compte';

  @override
  String get authPassword => 'Mot de passe';

  @override
  String get authVerificationCode => 'Code';

  @override
  String get authSendCode => 'Envoyer le code';

  @override
  String get authAccountPlaceholder => 'Email ou téléphone';

  @override
  String get authPasswordPlaceholder => 'Entrez le mot de passe';

  @override
  String get authCodePlaceholder => 'Code à 6 chiffres';

  @override
  String get authNamePlaceholder => 'Choisissez un nom';

  @override
  String get authAccountHint => 'Email ou téléphone';

  @override
  String get authNewPassword => 'Nouveau mot de passe';

  @override
  String get authOldPassword => 'Mot de passe actuel';

  @override
  String get authConfirmPassword => 'Confirmer le mot de passe';

  @override
  String get authPasswordRequirement =>
      'Au moins 6 caractères avec majuscule, minuscule et chiffre';

  @override
  String get authCodeLogin => 'Connexion par code';

  @override
  String get authPasswordLogin => 'Connexion par mot de passe';

  @override
  String get authAlreadyHaveAccount => 'Déjà un compte ?';

  @override
  String get authNoAccount => 'Pas de compte ?';

  @override
  String get authForgotPasswordPrompt => 'Mot de passe oublié ?';

  @override
  String get authSendCodeSuccess => 'Code envoyé';

  @override
  String get authSendCodeFailed => 'Échec de lenvoi du code';

  @override
  String get authLoginSuccess => 'Connexion réussie';

  @override
  String get authLoginFailed => 'Échec de connexion';

  @override
  String get authRegisterSuccess => 'Inscription réussie';

  @override
  String get authRegisterFailed => 'Échec dinscription';

  @override
  String get authResetFailed => 'Échec de réinitialisation';

  @override
  String get authChangePasswordFailed => 'Échec du changement';

  @override
  String get authVerifyFailed => 'Échec de vérification';

  @override
  String get authUsernameOrPasswordWrong =>
      'Identifiant ou mot de passe incorrect';

  @override
  String get authRegisterVerifyTitle => 'Vérifier linscription';

  @override
  String get authRegisterVerifyHint => 'Entrez le code envoyé';

  @override
  String get authSelectAvatar => 'Choisir un avatar';

  @override
  String get authRandomAvatar => 'Aléatoire';

  @override
  String get authPickFromGallery => 'Depuis la galerie';

  @override
  String get authTakePhoto => 'Prendre une photo';

  @override
  String get authResendCode => 'Renvoyer le code';

  @override
  String get profileInfo => 'Informations';

  @override
  String get profileSecurity => 'Sécurité';

  @override
  String get profileSocial => 'Social';

  @override
  String get profileBindings => 'Liaisons';

  @override
  String get profileNickname => 'Pseudo';

  @override
  String get profileBio => 'Bio';

  @override
  String get profileEmail => 'Email';

  @override
  String get profilePhone => 'Téléphone';

  @override
  String get profileEmailVerified => 'Vérifié';

  @override
  String get profileEmailNotVerified => 'Non vérifié';

  @override
  String get profileVerifyEmail => 'Vérifier';

  @override
  String get profileVerifyEmailTitle => 'Vérification email';

  @override
  String get profileEnterCode => 'Entrez le code';

  @override
  String get profileEnterCodeHint => 'Entrez le code reçu';

  @override
  String get profileConfirmVerify => 'Confirmer';

  @override
  String get profileNotLoggedIn => 'Non connecté';

  @override
  String get profileNotLoggedInDesc => 'Connectez-vous pour voir votre profil.';

  @override
  String get profileGoLogin => 'Connexion';

  @override
  String get profileEditProfile => 'Modifier le profil';

  @override
  String get profileSaveChanges => 'Enregistrer';

  @override
  String get profileSaving => 'Enregistrement...';

  @override
  String get profileUpdated => 'Profil mis à jour';

  @override
  String get profileUpdateFailed => 'Échec de lenregistrement';

  @override
  String get profileNoNickname => 'Pas de pseudo';

  @override
  String get profileNoBio => 'Pas de bio';

  @override
  String get profileNoEmail => 'Non lié';

  @override
  String get profileClickToChangeAvatar => 'Appuyez pour changer';

  @override
  String get profileChangePasswordTitle => 'Changer le mot de passe';

  @override
  String get profileChangePasswordDesc => 'Mettre à jour le mot de passe';

  @override
  String get profileFollowBlock => 'Abonnements et blocages';

  @override
  String get profileFollowBlockDesc => 'Gérer les abonnements';

  @override
  String get profileAbout => 'À propos';

  @override
  String get profileTerms => 'Conditions dutilisation';

  @override
  String get profileTermsDesc => 'Voir les conditions';

  @override
  String get profilePrivacy => 'Confidentialité';

  @override
  String get profilePrivacyDesc => 'Comment nous protégeons vos données';

  @override
  String get legalOpenInBrowser => 'Ouvrir dans le navigateur';

  @override
  String get profileDisplaySettings => 'Affichage';

  @override
  String get profileManageSocialDesc => 'Gérer les connexions externes';

  @override
  String get profileNavTitle => 'Moi';

  @override
  String get profilePublicProfile => 'Profil';

  @override
  String get profileUnknownDate => 'Inconnu';

  @override
  String get profileEmailVerifySuccess => 'Email vérifié';

  @override
  String get profileSubmitting => 'Envoi...';

  @override
  String get profileLogoutDesc => 'Effacer la session';

  @override
  String get profileFollowers => 'Abonnés';

  @override
  String get profileFollowing => 'Abonnements';

  @override
  String get profileFollow => 'Suivre';

  @override
  String get profileUnfollow => 'Abonné';

  @override
  String get profileBlock => 'Bloquer';

  @override
  String get profileUnblock => 'Bloqué';

  @override
  String get profileThisIsYou => 'Cest vous';

  @override
  String get profileManageMyProfile => 'Gérer mon profil';

  @override
  String get profileJoinDate => 'Inscrit le';

  @override
  String get profileOwnerLowkey => 'Cette personne na pas encore écrit de bio.';

  @override
  String get profileRecentPosts => 'Publications récentes';

  @override
  String get profileRecentPostsSubtitle => 'Voir les publications récentes';

  @override
  String get profileNoPublicPosts => 'Pas de publications';

  @override
  String get profileNoFollows => 'Aucun abonnement';

  @override
  String get profileReachedEnd => 'Fin de la liste';

  @override
  String get postCreate => 'Publier';

  @override
  String get postCreatePublishing => 'Publication...';

  @override
  String get postCreatePublish => 'Publier';

  @override
  String get postCreateTitle => 'Titre';

  @override
  String get postCreateTitleEmpty => 'Entrez un titre';

  @override
  String postCreateTitleTooLong(int max) {
    return 'Le titre ne peut dépasser $max caractères';
  }

  @override
  String get postCreateContent => 'Quoi de neuf ?';

  @override
  String get postCreateContentEmpty =>
      'Saisissez du contenu ou ajoutez une image';

  @override
  String postCreateContentTooLong(int max) {
    return 'Le contenu ne peut dépasser $max caractères';
  }

  @override
  String get postCreateImages => 'Images';

  @override
  String get postCreateAddImages => 'Ajouter des images';

  @override
  String get postCreateNoImages => 'Aucune image';

  @override
  String get postCreateTag => 'Tag';

  @override
  String get postCreateNoTag => 'Pas de tag';

  @override
  String get postCreated => 'Publié';

  @override
  String get postCreateFailed => 'Échec de publication';

  @override
  String get postUploading => 'Téléchargement...';

  @override
  String get postImagesUploadFailed => 'Échec du téléchargement';

  @override
  String get postDetail => 'Détails';

  @override
  String get postDetailTitle => 'Détails';

  @override
  String get postNotFound => 'Publication introuvable';

  @override
  String get postDeleted => 'Publication supprimée';

  @override
  String get postDeleteConfirm => 'Supprimer cette publication ?';

  @override
  String get postEdit => 'Modifier';

  @override
  String get postNoComments => 'Pas de commentaires';

  @override
  String get postWriteComment => 'Écrire un commentaire...';

  @override
  String get postCommentSent => 'Commentaire publié';

  @override
  String get postCommentFailed => 'Échec denvoi';

  @override
  String get postShareTitle => 'Publication LightHub';

  @override
  String postShareText(String name, String title) {
    return 'Publication de $name: $title';
  }

  @override
  String get postCommentSortNewest => 'Récents';

  @override
  String get postCommentSortOldest => 'Anciens';

  @override
  String get postCommentSortHot => 'Populaires';

  @override
  String get postLoadMore => 'Charger plus';

  @override
  String get postLoading => 'Chargement...';

  @override
  String get postUserNotFound => 'Utilisateur introuvable';

  @override
  String get postPleaseLogin => 'Veuillez vous connecter';

  @override
  String get postImageSaveSuccess => 'Image enregistrée';

  @override
  String get postImageSaveFailed => 'Échec de sauvegarde';

  @override
  String get postTagTitle => 'Tags';

  @override
  String get postTagEmpty => 'Pas de publications';

  @override
  String get homeSearchPlaceholder => 'Rechercher...';

  @override
  String get homeEmpty => 'Pas de publications';

  @override
  String get homeHotEmpty => 'Pas de tendances';

  @override
  String get notificationTitle => 'Notifications';

  @override
  String get notificationEmpty => 'Pas de notifications';

  @override
  String get notificationPushSettings => 'Paramètres push';

  @override
  String get notificationEmail => 'Notifications email';

  @override
  String get notificationEmailDesc => 'Recevoir les notifications par email';

  @override
  String get notificationCommentPush => 'Réponses aux commentaires';

  @override
  String get notificationCommentPushDesc => 'Push pour les réponses';

  @override
  String get notificationHotListPush => 'Top quotidien';

  @override
  String get notificationHotListPushDesc => 'Recevoir le top chaque matin';

  @override
  String get notificationSaving => 'Enregistrement...';

  @override
  String get notificationSaveSettings => 'Enregistrer';

  @override
  String get notificationSaved => 'Enregistré';

  @override
  String get notificationSaveFailed => 'Échec';

  @override
  String get notificationTypeCommentReplyTitle => 'Réponse';

  @override
  String notificationTypeCommentReplyContent(
    String commenterName,
    String bodySnippet,
  ) {
    return '$commenterName vous a répondu: $bodySnippet';
  }

  @override
  String get notificationTypePostReplyTitle => 'Nouveau commentaire';

  @override
  String notificationTypePostReplyContent(
    String commenterName,
    String bodySnippet,
  ) {
    return '$commenterName a commenté votre publication: $bodySnippet';
  }

  @override
  String get notificationTypeHotListTitle => '🔥 Top du jour';

  @override
  String get notificationTypeHotListHeader =>
      'Voyez ce dont tout le monde parle :';

  @override
  String get notificationTypeReviewTitle => 'Résultat de l\'examen';

  @override
  String get notificationTypeReviewEntityPost => 'votre publication';

  @override
  String get notificationTypeReviewEntityComment => 'votre commentaire';

  @override
  String get notificationTypeReviewEntityTeacherComment =>
      'votre avis enseignant';

  @override
  String notificationTypeReviewApproved(String entity, String name) {
    return '$entity \'$name\' a été approuvé(e)';
  }

  @override
  String notificationTypeReviewRejected(
    String entity,
    String name,
    String reason,
  ) {
    return '$entity \'$name\' a été rejeté(e): $reason';
  }

  @override
  String get notificationTypeSystemTitle => 'Notification système';

  @override
  String get hotRank => 'Tendances';

  @override
  String hotWatch(int count) {
    return '$count vues';
  }

  @override
  String get likePost => 'Jaime';

  @override
  String get dislikePost => 'Je naime pas';

  @override
  String get verified => 'Vérifié';

  @override
  String get unverified => 'Non vérifié';

  @override
  String get dateJustNow => 'à linstant';

  @override
  String dateMinutesAgo(int minutes) {
    return 'il y a $minutes min';
  }

  @override
  String dateHoursAgo(int hours) {
    return 'il y a $hours h';
  }

  @override
  String dateDaysAgo(int days) {
    return 'il y a $days j';
  }

  @override
  String get dateYesterday => 'hier';

  @override
  String get privacyPolicy => 'Confidentialité';

  @override
  String get termsOfService => 'Conditions dutilisation';

  @override
  String get settingsTitle => 'Paramètres';

  @override
  String get settingsLanguage => 'Langue';

  @override
  String get settingsLanguageTitle => 'Paramètres de langue';

  @override
  String successUploadImages(int count) {
    return '$count images téléchargées';
  }

  @override
  String get errorGeneral => 'Échec de lopération';

  @override
  String get errorNetworkTimeout => 'Délai de connexion dépassé';

  @override
  String get errorNetworkFailed => 'Échec de connexion réseau';

  @override
  String get errorRequestCancelled => 'Requête annulée';

  @override
  String get errorFileUnsupported => 'Type de fichier non pris en charge';

  @override
  String get errorFileNotFound => 'Fichier introuvable';

  @override
  String get errorFileUploadFailed => 'Échec du téléchargement';

  @override
  String get errorAvatarUploadFailed => 'Échec du téléchargement';

  @override
  String get errorServerError => 'Erreur serveur';

  @override
  String get errorMessage_k1001 => 'Format de requête invalide';

  @override
  String get errorMessage_k2001 => 'Utilisateur introuvable';

  @override
  String get errorMessage_k2002 => 'Compte déjà existant';

  @override
  String get errorMessage_k2003 =>
      'Utilisateur introuvable ou mauvais mot de passe';

  @override
  String get errorMessage_k2004 => 'Compte désactivé';

  @override
  String get errorMessage_k3001 => 'Code invalide ou expiré';

  @override
  String get errorMessage_k3002 => 'Session dinscription expirée';

  @override
  String get errorMessage_k3003 => 'Code invalide ou expiré';

  @override
  String get errorMessage_k4001 => 'Permissions insuffisantes';

  @override
  String get errorMessage_k4002 => 'Jeton invalide ou expiré';

  @override
  String get errorMessage_k5001 => 'Publication introuvable';

  @override
  String get errorMessage_k5002 => 'Commentaire introuvable';

  @override
  String get errorMessage_k6001 => 'Échec de lopération';

  @override
  String get errorMessage_k6002 => 'Échec du cache';

  @override
  String get errorMessage_k6003 => 'Échec du service externe';

  @override
  String get errorMessage_k7001 => 'Échec du suivi';

  @override
  String get errorMessage_k7002 => 'Échec du désabonnement';

  @override
  String get errorMessage_k7003 => 'Échec du blocage';

  @override
  String get errorMessage_k7004 => 'Échec du déblocage';

  @override
  String get errorMessage_k8001 => 'Type non pris en charge';

  @override
  String get errorMessage_k8002 => 'Taille de fichier dépassée';

  @override
  String get errorMessage_k9001 => 'Échec de la revue';

  @override
  String get errorMessage_k10001 => 'Fournisseur non pris en charge';

  @override
  String get oauthGithub => 'GitHub';

  @override
  String get oauthGoogle => 'Google';

  @override
  String get oauthWeixin => 'WeChat';

  @override
  String get oauthOurs => 'Compte campus';

  @override
  String get oauthOtherMethods => 'Autres méthodes';

  @override
  String get oauthBindTitle => 'Lier un compte';

  @override
  String get oauthBindSuccess => 'Liaison réussie';

  @override
  String get oauthBindFailed => 'Échec de la liaison';

  @override
  String get oauthUnbind => 'Délier';

  @override
  String get oauthUnbindConfirm => 'Délier ce compte ?';

  @override
  String get oauthGoBind => 'Lier';

  @override
  String get oauthNotBound => 'Non lié';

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
  String get validatorAccountRequired => 'Veuillez entrer votre compte';

  @override
  String get validatorPasswordRequired => 'Veuillez entrer le mot de passe';

  @override
  String get validatorCodeRequired => 'Veuillez entrer le code';

  @override
  String get validatorNameRequired => 'Veuillez entrer un nom';

  @override
  String validatorNameTooLong(int max) {
    return 'Le nom ne peut dépasser $max caractères';
  }

  @override
  String get validatorConfirmPasswordMismatch =>
      'Les mots de passe ne correspondent pas';

  @override
  String get validatorPasswordWeak =>
      '6+ caractères avec majuscule, minuscule et chiffre';

  @override
  String get validatorEmailInvalid => 'Email invalide';

  @override
  String get oauthWebViewCantReceive => 'Impossible de recevoir le rappel';

  @override
  String get oauthWebViewCantOpenBrowser => 'Impossible douvrir le navigateur';

  @override
  String get oauthWebViewCantInitiate => 'Impossible de démarrer';

  @override
  String get oauthWebViewLoginFailed => 'Échec, jeton manquant';

  @override
  String get oauthWebViewOpenBrowser => 'Ouverture du navigateur';

  @override
  String get oauthWebViewAuthorizeInBrowser =>
      'Terminez lautorisation dans le navigateur';

  @override
  String get oauthWebViewAutoReturn => 'Retour automatique après';

  @override
  String get oauthWebViewOpening => 'Ouverture';

  @override
  String get oauthWebViewReopen => 'Rouvrir';

  @override
  String oauthBindProvider(String provider) {
    return 'Lier $provider';
  }

  @override
  String oauthLoginProvider(String provider) {
    return 'Connexion $provider';
  }

  @override
  String get verifyCodeSentContinue =>
      'Code envoyé, continuez la réinitialisation';

  @override
  String get loginFailedCheckAccount => 'Échec, vérifiez vos identifiants';

  @override
  String get loginFailedCheckCode => 'Échec, vérifiez le code';

  @override
  String get displayName => 'Nom affiché';

  @override
  String get uploadingImages => 'Téléchargement des images...';

  @override
  String postWatchCount(int count) {
    return '$count vues';
  }

  @override
  String get commentBindingSuccess => 'Liaison réussie';

  @override
  String get commentBindingSuccessRefreshFailed =>
      'Lié, mais échec du rafraîchissement';

  @override
  String get postEditTitle => 'Modifier';

  @override
  String get postDeleteTitle => 'Supprimer';

  @override
  String get postSelectTag => 'Choisir tag';

  @override
  String get postTagAdminPreset => 'Tags prédéfinis';

  @override
  String get postEmptyCommentCTA => 'Partagez votre avis, soyez le premier !';

  @override
  String postCommentCount(int count) {
    return '$count commentaires';
  }

  @override
  String get passwordResetSuccess =>
      'Mot de passe réinitialisé, reconnectez-vous';

  @override
  String get registerComplete => 'Inscription terminée, connectez-vous';

  @override
  String get goBack => 'Retour';

  @override
  String codeSentToAccount(String account) {
    return 'Code envoyé à $account';
  }

  @override
  String get codeMinLength => 'Le code doit contenir au moins 4 caractères';

  @override
  String get regenerateInstructions => 'Recevoir les instructions';

  @override
  String get passwordNewPlaceholder => 'Nouveau mot de passe';

  @override
  String get passwordRequirementHint => 'Mot de passe: 6+ caractères';

  @override
  String get authAgreeToTermsPrefix => 'Jai lu et jaccepte les';

  @override
  String get authAnd => 'et';

  @override
  String get authMustAgreeTerms =>
      'Veuillez lire et accepter les conditions d\'utilisation et la politique de confidentialité';

  @override
  String get noTagAvailable => 'Aucun tag disponible';

  @override
  String get enterTagPage => 'Entrer dans la page du tag';

  @override
  String get chooseTagHint => 'Choisissez un tag pour voir les publications.';

  @override
  String get unnamedTag => 'Tag sans nom';

  @override
  String get waitFirstPoster => 'Attendez le premier post ou rafraîchissez.';

  @override
  String get tryDifferentKeyword => 'Essayez un autre mot-clé';

  @override
  String get refreshingPosts => 'Actualisation...';

  @override
  String get searching => 'Recherche...';

  @override
  String get loadingFailed => 'Échec du chargement';

  @override
  String get hotListEmpty => 'Liste vide';

  @override
  String get hotListEmptyDesc => 'Les posts populaires apparaîtront ici.';

  @override
  String get validatorCodeRequiredToken => 'Entrez le code ou le jeton';

  @override
  String validatorAccountTooLong(int max) {
    return 'Le compte ne peut dépasser $max caractères';
  }

  @override
  String get validatorEmailOrPhoneRequired => 'Email ou téléphone requis';

  @override
  String get validatorPasswordMinLength => 'Mot de passe: 6 caractères minimum';

  @override
  String get reply => 'Répondre';

  @override
  String get editPostAction => 'Modifier';

  @override
  String get deletePostAction => 'Supprimer';

  @override
  String get share => 'Partager';

  @override
  String get myProfile => 'Mon profil';

  @override
  String get nextExit => 'Appuyez à nouveau pour quitter l\'application';

  @override
  String get anonymousUser => 'Anonyme';

  @override
  String get postUnnamed => 'Publication sans titre';

  @override
  String get postNoContent => 'Cette publication n\'a pas de contenu.';

  @override
  String get postNoContentDesc => 'Cette publication n\'a pas de description.';

  @override
  String get postNoDescription =>
      'Cette publication n\'a pas encore de description.';

  @override
  String get postDetailNotFound => 'Détail de la publication introuvable';

  @override
  String get postDataEmpty => 'Données de la publication vides';

  @override
  String postCommentTooLong(int max) {
    return 'Le commentaire ne peut dépasser $max caractères';
  }

  @override
  String get postUpdated => 'Publication mise à jour';

  @override
  String get replyComment => 'Répondre au commentaire';

  @override
  String get replyHint => 'Entrez votre réponse';

  @override
  String get replySent => 'Réponse envoyée';

  @override
  String get editCommentTitle => 'Modifier le commentaire';

  @override
  String get editCommentHint => 'Mettre à jour le contenu';

  @override
  String get commentUpdated => 'Commentaire mis à jour';

  @override
  String get commentDeleteConfirm => 'Supprimer ce commentaire ?';

  @override
  String get commentDeleted => 'Commentaire supprimé';

  @override
  String get shareFailed => 'Échec du partage, réessayez plus tard';

  @override
  String get shareImageFailed => 'Échec du transfert de l\'image';

  @override
  String get noPhotoPermission =>
      'Pas d\'autorisation photo, impossible d\'enregistrer';

  @override
  String get imageSaveFailed => 'Échec de l\'enregistrement de l\'image';

  @override
  String get imageActions => 'Actions sur l\'image';

  @override
  String imageCurrentPosition(int current, int total) {
    return 'Image : $current / $total';
  }

  @override
  String get saveImageAction => 'Enregistrer l\'image';

  @override
  String get forwardImage => 'Transférer l\'image';

  @override
  String get forwardImageTitle => 'Transférer l\'image';

  @override
  String blockConfirmMessage(String name) {
    return 'Bloquer $name ? Vous ne verrez plus ses publications.';
  }

  @override
  String get blockSuccess => 'Utilisateur bloqué';

  @override
  String get tagUnavailableTitle => 'Tag indisponible';

  @override
  String get tagNotFoundDesc => 'Tag introuvable.';

  @override
  String get tagGoHome => 'Accueil';

  @override
  String get tagSearchPlaceholder => 'Rechercher des publications sous ce tag';

  @override
  String get tagNoPostsDesc => 'Les publications apparaîtront ici.';

  @override
  String get tagNoSearchResultsDesc => 'Essayez un autre mot-clé.';

  @override
  String get tagRefreshingPosts => 'Actualisation...';

  @override
  String get tagSearching => 'Recherche...';

  @override
  String get homeNoSearchResults => 'Aucune publication trouvée';

  @override
  String get captchaFailed => 'Échec de la vérification, réessayez';

  @override
  String get captchaVerifyFailed => 'Vérification échouée, réessayez';

  @override
  String get captchaComplete => 'Veuillez terminer la vérification';

  @override
  String get captchaDragSlider => 'Faites glisser le curseur pour aligner';

  @override
  String get captchaDragComplete => 'Faites glisser pour terminer';

  @override
  String get captchaRefreshLabel => 'Actualiser';

  @override
  String get passwordChanged => 'Mot de passe modifié avec succès';

  @override
  String get currentPasswordPlaceholder => 'Mot de passe actuel';

  @override
  String get enterCurrentPassword => 'Entrez votre mot de passe actuel';

  @override
  String get newPasswordPlaceholder =>
      'Nouveau mot de passe, au moins 6 caractères';

  @override
  String get enterNewPassword => 'Entrez un nouveau mot de passe';

  @override
  String passwordMinLength(int min) {
    return 'Le mot de passe doit avoir au moins $min caractères';
  }

  @override
  String passwordMaxLength(int max) {
    return 'Le mot de passe ne peut dépasser $max caractères';
  }

  @override
  String get confirmPasswordPlaceholder => 'Confirmer le nouveau mot de passe';

  @override
  String get passwordsMismatch => 'Les mots de passe ne correspondent pas';

  @override
  String get profileBioPlaceholder => 'Bio';

  @override
  String profileBioTooLong(int max) {
    return 'La bio ne peut dépasser $max caractères';
  }

  @override
  String get profileNotSet => 'Non défini';

  @override
  String get profileConfirmLogout => 'Confirmer la déconnexion ?';

  @override
  String get profileConfirmLogoutDesc =>
      'La déconnexion effacera votre session.';

  @override
  String get profileUnfollowLabel => 'Se désabonner';

  @override
  String get profileUnblockLabel => 'Débloquer';

  @override
  String get profileFollowingEmptyDesc =>
      'Découvrez et suivez des utilisateurs';

  @override
  String get profileBlockListEmptyDesc => 'Votre liste de blocage est vide';

  @override
  String get profileLoadFailed => 'Échec du chargement du profil';

  @override
  String get userInfoLoadFailed => 'Échec du chargement des infos utilisateur';

  @override
  String get bindingTitle => 'Liaisons tierces';

  @override
  String get bindingSubtitle =>
      'Associez votre compte pour une connexion rapide';

  @override
  String get bindingFirstWarning =>
      'Veuillez d\'abord lier un email ou un téléphone';

  @override
  String bindingUnbindCheckTitle(String provider) {
    return 'Délier $provider';
  }

  @override
  String get bindingUnbindCheckDesc =>
      'Vérification par email ou téléphone requise.';

  @override
  String get bindingContinue => 'Continuer';

  @override
  String bindingUnboundSuccess(String provider) {
    return '$provider a été délié';
  }

  @override
  String get bindingBound => 'Lié';

  @override
  String get bindingUnbind => 'Délier';

  @override
  String get bindingGoBind => 'Lier';

  @override
  String get bindingEmailTab => 'Email';

  @override
  String get bindingPhoneTab => 'Téléphone';

  @override
  String get bindingCodeSent => 'Code envoyé';

  @override
  String get bindingEnterCode => 'Entrez le code de vérification';

  @override
  String bindingUnbindTitle(String provider) {
    return 'Délier $provider';
  }

  @override
  String get bindingUnbindDesc =>
      'Choisissez email ou téléphone pour recevoir le code.';

  @override
  String get bindingSendCode => 'Envoyer';

  @override
  String get bindingSending => 'Envoi...';

  @override
  String get bindingConfirmUnbind => 'Confirmer la déliaison';

  @override
  String get bindingUnbinding => 'Déliaison...';

  @override
  String codeResendAfterSeconds(int seconds) {
    return '${seconds}s pour renvoyer';
  }

  @override
  String get pushNotificationChannelName => 'Notifications LightHub';

  @override
  String get pushNotificationChannelDesc =>
      'Pour les réponses, tendances et système';

  @override
  String get pushTokenUpdateFailed => 'Échec de mise à jour du token push';

  @override
  String get serviceErrorFollow =>
      'Erreur de format de réponse du service de suivi';

  @override
  String get serviceErrorNotification =>
      'Erreur de format de réponse des notifications';

  @override
  String get serviceErrorComment =>
      'Erreur de format de réponse des commentaires';

  @override
  String get serviceErrorUser =>
      'Erreur de format de réponse du service utilisateur';

  @override
  String get serviceErrorPost => 'Erreur de format de réponse des publications';

  @override
  String get detailLoadFailed => 'Échec du chargement des détails';

  @override
  String get tokenRefreshIncomplete =>
      'Échec du rafraîchissement du token : données incomplètes';

  @override
  String get changeActionLabel => 'Modifier';

  @override
  String get editedLabel => 'Modifié';

  @override
  String lastUpdatedLabel(String date) {
    return 'Dernière mise à jour : $date';
  }

  @override
  String get feedbackTitle => 'Commentaires';

  @override
  String get feedbackSubtitle =>
      'Signalez un problème ou suggérez une amélioration';

  @override
  String get feedbackContentLabel => 'Description';

  @override
  String get feedbackContentPlaceholder => 'Décrivez le problème rencontré';

  @override
  String get feedbackContentRequired => 'Veuillez décrire le problème';

  @override
  String get feedbackContactLabel => 'Contact';

  @override
  String get feedbackContactPlaceholder => 'Téléphone / E-mail / QQ, etc.';

  @override
  String get feedbackContactRequired => 'Veuillez fournir vos coordonnées';

  @override
  String get feedbackImagesLabel => 'Images (facultatif, jusqu\'à 6)';

  @override
  String get feedbackAddImage => 'Ajouter une image';

  @override
  String get feedbackSubmitting => 'Envoi…';

  @override
  String get feedbackSubmitSuccess =>
      'Votre message a été envoyé. Merci pour votre soutien !';

  @override
  String get feedbackPickImageFailed =>
      'Échec de la sélection de l\'image, veuillez réessayer';

  @override
  String get feedbackImageTooMany => 'Jusqu\'à 6 images';

  @override
  String get profileAppSettings => 'Réglages de l\'application';

  @override
  String get permissionSettingsTitle => 'Gestion des autorisations';

  @override
  String get permissionSettingsEntryDesc =>
      'Voir les autorisations système demandées';

  @override
  String get permissionSettingsIntro =>
      'LightHub ne demande des autorisations que lors de l\'utilisation des fonctions concernées. La liste peut varier selon le système ; vérifiez leur état ici ou modifiez-le à tout moment dans les réglages système.';

  @override
  String get permissionSectionTitle => 'Autorisations système';

  @override
  String permissionSummary(int granted, int total) {
    return '$granted sur $total activées';
  }

  @override
  String get permissionNotificationsTitle => 'Notifications';

  @override
  String get permissionNotificationsDesc =>
      'Recevoir les réponses aux commentaires, les alertes de tendances et les messages système';

  @override
  String get permissionCameraTitle => 'Appareil photo';

  @override
  String get permissionCameraDesc =>
      'Prendre des photos de profil et de publication';

  @override
  String get permissionCameraNeeded =>
      'L\'accès à l\'appareil photo est désactivé. Activez-le dans les réglages système';

  @override
  String get permissionPhotosTitle => 'Photos';

  @override
  String get permissionPhotosDesc =>
      'Choisir des images dans la galerie ou enregistrer les images des publications';

  @override
  String get permissionStatusGranted => 'Activée';

  @override
  String get permissionStatusLimited => 'Partielle';

  @override
  String get permissionStatusDenied => 'Désactivée';

  @override
  String get permissionStatusPermanentlyDenied => 'Bloquée';

  @override
  String get permissionStatusRestricted => 'Restreinte';

  @override
  String get permissionOpenSettings => 'Ouvrir les réglages système';

  @override
  String get permissionSettingsHint =>
      'Si le système ne propose plus la demande, activez l\'autorisation manuellement dans les réglages système.';

  @override
  String get permissionManageDialogTitle => 'Gérer dans les réglages système';

  @override
  String get permissionManageDialogMessage =>
      'Pour activer, désactiver ou ajuster cette autorisation, utilisez les réglages système.';

  @override
  String get permissionGrantedToast => 'Autorisation activée';

  @override
  String get permissionRequestDenied =>
      'Autorisation non accordée. Réessayez plus tard';

  @override
  String get permissionRequestFailed =>
      'Échec de la demande d\'autorisation. Réessayez plus tard';

  @override
  String get permissionUnsupportedTitle =>
      'Gestion des autorisations indisponible sur cette plateforme';

  @override
  String get permissionUnsupportedDesc =>
      'Gérez les autorisations de l\'application sur un appareil iOS ou Android.';

  @override
  String get permissionLoadFailed =>
      'Impossible de charger l\'état des autorisations';

  @override
  String get permissionLoadFailedDesc => 'Veuillez réessayer plus tard';

  @override
  String courseCommentsCount(int count) {
    return '$count avis';
  }

  @override
  String get courseCommentsDistribution => 'Répartition des notes';

  @override
  String get courseCommentsAllTeachers =>
      'Inclut les avis approuvés de tous les enseignants de ce cours';

  @override
  String get courseCommentsEmpty =>
      'Aucun cours avec des avis approuvés trouvé.';

  @override
  String get appVersionTitle => 'Version de l\'application';

  @override
  String appVersionCheckSubtitle(String version) {
    return 'Version $version · Appuyez pour vérifier les mises à jour';
  }

  @override
  String appVersionCurrentSubtitle(String version) {
    return 'Version $version';
  }

  @override
  String get appUpdateChecking => 'Vérification des mises à jour…';

  @override
  String appUpdateAvailableTitle(String version) {
    return 'Nouvelle version disponible ($version)';
  }

  @override
  String get appUpdateNoNotes =>
      'Cette version inclut des améliorations et des corrections de bugs.';

  @override
  String get appUpdateDownload => 'Télécharger';

  @override
  String get appUpdateLater => 'Plus tard';

  @override
  String get appUpdateIgnoreVersion => 'Ignorer cette version';

  @override
  String get appUpdateUpToDate => 'Vous utilisez déjà la dernière version';

  @override
  String get appUpdateCheckFailed =>
      'Échec de la vérification des mises à jour. Veuillez réessayer plus tard.';

  @override
  String get appUpdateOpenDownloadFailed =>
      'Impossible d\'ouvrir le lien de téléchargement.';

  @override
  String get appUpdateDownloadOpened =>
      'Lien de téléchargement ouvert dans le navigateur';

  @override
  String get settingsLiquidGlass => 'Liquid Glass';

  @override
  String get settingsLiquidGlassDesc =>
      'Utiliser des surfaces Liquid Glass réfractives';

  @override
  String get settingsLiquidGlassUnsupported =>
      'Indisponible sur cet appareil ou avec ce réglage de contraste ; l\'effet verre dépoli est utilisé';

  @override
  String get authSendingCode => 'Envoi...';

  @override
  String get authLoginVerifyTitle => 'Saisir le code';
}
