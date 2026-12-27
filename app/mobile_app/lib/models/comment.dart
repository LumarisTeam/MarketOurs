import 'package:json_annotation/json_annotation.dart';

import 'user.dart';

part 'comment.g.dart';

@JsonSerializable()
class CommentDto {
  final String id;
  final String? content;
  final List<String>? images;
  final int? likes;
  final int? dislikes;
  final bool? isLiked;
  final bool? isDisliked;
  final DateTime? createdAt;
  final DateTime? updatedAt;
  final String? userId;
  final UserSimpleDto? author;
  final String? postId;
  final String? parentCommentId;
  final List<CommentDto>? repliedComments;
  @JsonKey(name: 'ipLocation')
  final String? ipLocation;
  final bool? isReview;
  final String? aiReason;
  final DateTime? aiReviewedOn;
  final DateTime? reviewedOn;
  final String? reviewedBy;

  CommentDto({
    required this.id,
    this.content,
    this.images,
    this.likes,
    this.dislikes,
    this.isLiked,
    this.isDisliked,
    this.createdAt,
    this.updatedAt,
    this.userId,
    this.author,
    this.postId,
    this.parentCommentId,
    this.repliedComments,
    this.ipLocation,
    this.isReview,
    this.aiReason,
    this.aiReviewedOn,
    this.reviewedOn,
    this.reviewedBy,
  });

  CommentDto copyWith({
    String? content,
    List<String>? images,
    int? likes,
    int? dislikes,
    bool? isLiked,
    bool? isDisliked,
    UserSimpleDto? author,
    List<CommentDto>? repliedComments,
  }) => CommentDto(
    id: id,
    content: content ?? this.content,
    images: images ?? this.images,
    likes: likes ?? this.likes,
    dislikes: dislikes ?? this.dislikes,
    isLiked: isLiked ?? this.isLiked,
    isDisliked: isDisliked ?? this.isDisliked,
    createdAt: createdAt,
    updatedAt: updatedAt,
    userId: userId,
    author: author ?? this.author,
    postId: postId,
    parentCommentId: parentCommentId,
    repliedComments: repliedComments ?? this.repliedComments,
    ipLocation: ipLocation,
    isReview: isReview,
    aiReason: aiReason,
    aiReviewedOn: aiReviewedOn,
    reviewedOn: reviewedOn,
    reviewedBy: reviewedBy,
  );

  factory CommentDto.fromJson(Map<String, dynamic> json) =>
      _$CommentDtoFromJson(json);
  Map<String, dynamic> toJson() => _$CommentDtoToJson(this);
}

@JsonSerializable()
class CommentCreateDto {
  final String content;
  @JsonKey(defaultValue: <String>[])
  final List<String> images;
  final String userId;
  final String postId;
  final String? parentCommentId;

  /// Upload key of the attached images, same contract as posts.
  @JsonKey(includeIfNull: false)
  final String? uploadKey;

  CommentCreateDto({
    required this.content,
    this.images = const [],
    required this.userId,
    required this.postId,
    this.parentCommentId,
    this.uploadKey,
  });

  factory CommentCreateDto.fromJson(Map<String, dynamic> json) =>
      _$CommentCreateDtoFromJson(json);
  Map<String, dynamic> toJson() => _$CommentCreateDtoToJson(this);
}

@JsonSerializable()
class CommentUpdateDto {
  final String content;
  @JsonKey(defaultValue: <String>[])
  final List<String> images;

  /// Upload key of the newly attached images, same contract as posts.
  @JsonKey(includeIfNull: false)
  final String? uploadKey;

  CommentUpdateDto({
    required this.content,
    this.images = const [],
    this.uploadKey,
  });

  factory CommentUpdateDto.fromJson(Map<String, dynamic> json) =>
      _$CommentUpdateDtoFromJson(json);
  Map<String, dynamic> toJson() => _$CommentUpdateDtoToJson(this);
}
