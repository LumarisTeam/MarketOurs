import '../models/auth.dart';
import 'school_gateway.dart' show JsonMap;

class SchoolInfo {
  const SchoolInfo({
    required this.slug,
    required this.name,
    this.description,
    this.region,
    this.joinPolicy = 'Closed',
    this.readPolicy = 'MembersOnly',
    this.teacherReviews = false,
    this.hotList = false,
    this.postReviewRequired = false,
  });

  factory SchoolInfo.fromJson(JsonMap json) {
    final features = json['features'] as JsonMap? ?? const {};
    return SchoolInfo(
      slug: json['slug'] as String,
      name: json['name'] as String,
      description: json['description'] as String?,
      region: json['region'] as String?,
      joinPolicy: json['joinPolicy'] as String? ?? 'Closed',
      readPolicy: json['readPolicy'] as String? ?? 'MembersOnly',
      teacherReviews: features['teacherReviews'] == true,
      hotList: features['hotList'] == true,
      postReviewRequired: features['postReviewRequired'] == true,
    );
  }

  final String slug;
  final String name;
  final String? description;
  final String? region;
  final String joinPolicy;
  final String readPolicy;
  final bool teacherReviews;
  final bool hotList;
  final bool postReviewRequired;

  bool get isPublic => readPolicy == 'Public';
}

/// 账号已验证，但还不能登录本校：需要确认入校，或已属于其他学校。
class SchoolEnrollmentRequired implements Exception {
  const SchoolEnrollmentRequired({
    this.reviewStatus,
    this.ticket,
    this.joinPolicy,
    this.currentSlug,
    this.currentName,
  });

  final String? reviewStatus;
  final String? ticket;
  final String? joinPolicy;
  final String? currentSlug;
  final String? currentName;
}

/// 登录结果中的令牌；尚未入校时抛出 [SchoolEnrollmentRequired]。
TokenDto tokenFromOutcome(Object? data) {
  final outcome = data! as JsonMap;
  final tokens = outcome['tokens'] as JsonMap?;
  if (tokens != null) return TokenDto.fromJson(tokens);
  if (outcome['status'] == null) return TokenDto.fromJson(outcome);
  final school = outcome['currentSchool'] as JsonMap?;
  throw SchoolEnrollmentRequired(
    reviewStatus: switch (outcome['status']) {
      'ReviewPending' => 'ReviewPending',
      'ReviewRejected' => 'ReviewRejected',
      _ => null,
    },
    ticket: outcome['ticket'] as String?,
    joinPolicy: outcome['joinPolicy'] as String?,
    currentSlug: school?['slug'] as String?,
    currentName: school?['name'] as String?,
  );
}

class AccountOverview {
  AccountOverview.fromJson(JsonMap json)
    : slug = (json['currentSchool'] as JsonMap?)?['slug'] as String?,
      name = (json['currentSchool'] as JsonMap?)?['name'] as String?,
      memberStatus = json['memberStatus'] as String?,
      identities = (json['identities'] as List? ?? const []).cast<String>(),
      maskedEmail = json['maskedEmail'] as String?,
      maskedPhone = json['maskedPhone'] as String?;

  final String? slug;
  final String? name;
  final String? memberStatus;
  final List<String> identities;
  final String? maskedEmail;
  final String? maskedPhone;
}

class TransferRequest {
  TransferRequest.fromJson(JsonMap json)
    : id = json['id'] as String,
      status = json['status'] as String,
      reason = json['reason'] as String? ?? '',
      decisionReason = json['decisionReason'] as String?;

  final String id;
  final String status;
  final String reason;
  final String? decisionReason;

  bool get isPending => status == 'Pending';
}
