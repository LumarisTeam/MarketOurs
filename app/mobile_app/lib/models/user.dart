import 'package:json_annotation/json_annotation.dart';

part 'user.g.dart';

@JsonSerializable()
class UserDto {
  final String id;
  final String? email;
  final String? phone;
  final String? name;
  final String? role;
  final String? avatar;
  final String? info;
  final DateTime? createdAt;
  final DateTime? lastLoginAt;
  final bool? isActive;
  final bool? isEmailVerified;
  final bool? isPhoneVerified;
  final String? pushSettings;
  final String? pushProvider;
  final String? githubId;
  final String? googleId;
  final String? weixinId;
  final String? oursId;

  UserDto({
    required this.id,
    this.email,
    this.phone,
    this.name,
    this.role,
    this.avatar,
    this.info,
    this.createdAt,
    this.lastLoginAt,
    this.isActive,
    this.isEmailVerified,
    this.isPhoneVerified,
    this.pushSettings,
    this.pushProvider,
    this.githubId,
    this.googleId,
    this.weixinId,
    this.oursId,
  });

  factory UserDto.fromJson(Map<String, dynamic> json) =>
      _$UserDtoFromJson(json);
  Map<String, dynamic> toJson() => _$UserDtoToJson(this);
}

@JsonSerializable()
class UserSimpleDto {
  final String? id;
  final String? name;
  final String? avatar;

  UserSimpleDto({this.id, this.name, this.avatar});

  factory UserSimpleDto.fromJson(Map<String, dynamic> json) =>
      _$UserSimpleDtoFromJson(json);
  Map<String, dynamic> toJson() => _$UserSimpleDtoToJson(this);
}

@JsonSerializable()
class UserCreateDto {
  final String account;
  final String password;
  final String name;
  final String? avatar;
  final String? role;
  final String? captchaToken;

  UserCreateDto({
    required this.account,
    required this.password,
    required this.name,
    this.avatar,
    this.role,
    this.captchaToken,
  });

  factory UserCreateDto.fromJson(Map<String, dynamic> json) =>
      _$UserCreateDtoFromJson(json);
  Map<String, dynamic> toJson() => _$UserCreateDtoToJson(this);
}

@JsonSerializable()
class UserUpdateDto {
  final String? name;
  final String? email;
  final String? phone;
  final String? avatar;
  final String? info;
  final String? githubId;
  final String? googleId;
  final String? weixinId;
  final String? oursId;

  UserUpdateDto({
    this.name,
    this.email,
    this.phone,
    this.avatar,
    this.info,
    this.githubId,
    this.googleId,
    this.weixinId,
    this.oursId,
  });

  factory UserUpdateDto.fromJson(Map<String, dynamic> json) =>
      _$UserUpdateDtoFromJson(json);
  Map<String, dynamic> toJson() => _$UserUpdateDtoToJson(this);
}

@JsonSerializable()
class PublicUserProfileDto {
  final String id;
  final String? name;
  final String? role;
  final String? avatar;
  final String? info;
  final DateTime? createdAt;
  final int followerCount;
  final int followingCount;
  final FollowStatsDto? relationshipStatus;

  PublicUserProfileDto({
    required this.id,
    this.name,
    this.role,
    this.avatar,
    this.info,
    this.createdAt,
    this.followerCount = 0,
    this.followingCount = 0,
    this.relationshipStatus,
  });

  factory PublicUserProfileDto.fromJson(Map<String, dynamic> json) =>
      _$PublicUserProfileDtoFromJson(json);
  Map<String, dynamic> toJson() => _$PublicUserProfileDtoToJson(this);
}

@JsonSerializable()
class FollowToggleResult {
  final bool isFollowing;
  final int followerCount;
  final int followingCount;

  FollowToggleResult({
    required this.isFollowing,
    required this.followerCount,
    required this.followingCount,
  });

  factory FollowToggleResult.fromJson(Map<String, dynamic> json) =>
      _$FollowToggleResultFromJson(json);
  Map<String, dynamic> toJson() => _$FollowToggleResultToJson(this);
}

@JsonSerializable()
class FollowStatsDto {
  final int followerCount;
  final int followingCount;
  final bool isFollowing;
  final bool isFollowedBy;
  final bool isBlocked;
  final bool isBlockedBy;

  FollowStatsDto({
    required this.followerCount,
    required this.followingCount,
    required this.isFollowing,
    required this.isFollowedBy,
    required this.isBlocked,
    required this.isBlockedBy,
  });

  factory FollowStatsDto.fromJson(Map<String, dynamic> json) =>
      _$FollowStatsDtoFromJson(json);
  Map<String, dynamic> toJson() => _$FollowStatsDtoToJson(this);
}

@JsonSerializable()
class ChangePasswordRequest {
  final String oldPassword;
  final String newPassword;

  ChangePasswordRequest({required this.oldPassword, required this.newPassword});

  factory ChangePasswordRequest.fromJson(Map<String, dynamic> json) =>
      _$ChangePasswordRequestFromJson(json);
  Map<String, dynamic> toJson() => _$ChangePasswordRequestToJson(this);
}
