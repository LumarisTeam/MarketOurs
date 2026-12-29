import 'package:dio/dio.dart';

import 'school_scope.dart';

typedef JsonMap = Map<String, dynamic>;
typedef _Map = Object? Function(Object? data);

/// 各服务沿用的校内路径与冻结的 `/v2/s/{slug}` 合同之间的唯一映射。
///
/// 没有对应 v2 接口的旧路径只服务西建大；在其他学校使用时直接拒绝，不会发出请求。
class SchoolGateway {
  SchoolGateway(this._fetch);

  /// 携带当前会话读取本校接口，用于需要两次读取的资料。
  final Future<JsonMap> Function(String path) _fetch;

  static const _mapperKey = 'schoolMapper';

  /// 滑块验证与第三方登录列表是匿名的平台能力，没有学校路径。
  static final _shared = RegExp(
    r'^/Auth/(captcha-challenge|verify-captcha|external-providers)$',
  );

  Future<void> translate(RequestOptions options, String slug) async {
    final path = options.path;
    if (path.startsWith('/v2/') || _shared.hasMatch(path)) return;
    for (final route in _routes) {
      if (route.method != options.method) continue;
      final match = route.pattern.firstMatch(path);
      if (match == null) continue;
      final request = _Request(options, match, slug, _fetch);
      final mapper = await route.apply(request);
      if (mapper != null) options.extra[_mapperKey] = mapper;
      return;
    }
    if (slug != legacySchoolSlug) {
      throw DioException(
        requestOptions: options,
        error: 'No school API for ${options.method} $path',
        response: Response(
          requestOptions: options,
          statusCode: 404,
          data: {'code': 404, 'errorCode': 5111, 'message': ''},
        ),
        type: DioExceptionType.badResponse,
      );
    }
  }

  void mapResponse(Response<dynamic> response) {
    final mapper = response.requestOptions.extra.remove(_mapperKey) as _Map?;
    final body = response.data;
    if (mapper == null || body is! JsonMap || body['data'] == null) return;
    response.data = {...body, 'data': mapper(body['data'])};
  }

  static final List<_Route> _routes = [
    _Route(
      'GET',
      r'^/Post$',
      (r) => _posts(r, r.query['Keyword'] == null ? '/Post' : '/Post/search'),
    ),
    _Route('GET', r'^/Post/search$', (r) => _posts(r, '/Post/search')),
    _Route(
      'GET',
      r'^/Post/user/([^/]+)$',
      (r) => _posts(r, '/members/${r[1]}/posts'),
    ),
    _Route(
      'GET',
      r'^/Post/hot$',
      (r) => r.to('/Post/hot', query: r.query, map: _list(_post)),
    ),
    _Route('POST', r'^/Post$', (r) => r.to('/Post', map: _object(_post))),
    _Route('GET', r'^/Post/([^/]+)/comments/(\w*)$', (r) {
      final byLikes =
          r[2].toLowerCase() == 'like' || r[2].toLowerCase() == 'hot';
      return r.to(
        '/Post/${r[1]}/comments',
        map: (data) => commentTree(data! as List, byLikes: byLikes),
      );
    }),
    _Route(
      '*',
      r'^/(Post|Comment)/([^/]+)/(like|dislike)$',
      (r) => r.to('/${r[1]}/${r[2]}/${r[3]}'),
    ),
    _Route(
      'GET',
      r'^/Post/([^/]+)$',
      (r) => r.to('/Post/${r[1]}', map: _object(_post)),
    ),
    _Route(
      'PUT',
      r'^/Post/([^/]+)$',
      (r) => r.to('/Post/${r[1]}', map: _object(_post)),
    ),
    _Route(
      'DELETE',
      r'^/(Post|Comment|TeacherComment)/([^/]+)$',
      (r) => r.to('/${r[1]}/${r[2]}'),
    ),

    _Route('POST', r'^/Comment(?:/([^/]+)/reply)?$', (r) {
      final parent = r.match.group(1);
      if (parent != null) {
        r.options.data = {
          ...(r.options.data as JsonMap),
          'parentCommentId': parent,
        };
      }
      return r.to('/Comment', map: _object(_comment));
    }),
    _Route(
      'GET',
      r'^/Comment/([^/]+)$',
      (r) => r.to('/Comment/${r[1]}', map: _object(_comment)),
    ),
    _Route(
      'PUT',
      r'^/Comment/([^/]+)$',
      (r) => r.to('/Comment/${r[1]}', map: _object(_comment)),
    ),

    _Route('GET', r'^/PostTag$', (r) => r.to('/PostTag')),
    _Route('GET', r'^/PostTag/([^/]+)$', (r) {
      final id = r[1];
      return r.to(
        '/PostTag',
        map: (data) => (data! as List)
            .cast<JsonMap>()
            .where((tag) => tag['id'] == id)
            .firstOrNull,
      );
    }),

    _Route('POST', r'^/Report$', (r) => r.to('/Report')),

    _Route(
      'GET',
      r'^/Notification$',
      (r) =>
          r.to('/Notification', query: r.paging(), map: _page((item) => item)),
    ),
    _Route(
      'GET',
      r'^/Notification/(unread-count|settings)$',
      (r) => r.to('/Notification/${r[1]}'),
    ),
    _Route(
      'PUT',
      r'^/Notification/settings$',
      (r) => r.to('/Notification/settings'),
    ),
    _Route(
      'POST',
      r'^/Notification/read-all$',
      (r) => r.to('/Notification/read-all'),
    ),
    _Route('POST', r'^/Notification/([^/]+)/read$', (r) {
      r.options.data = {
        'ids': [r[1]],
      };
      return r.to('/Notification/read');
    }),

    _Route(
      'GET',
      r'^/TeacherComment/mine$',
      (r) => r.to('/TeacherComment/mine', map: _list(_review)),
    ),
    _Route(
      'GET',
      r'^/TeacherComment/user/([^/]+)$',
      (r) => r.to('/TeacherComment/member/${r[1]}', map: _list(_review)),
    ),
    _Route(
      'GET',
      r'^/TeacherComment/search$',
      (r) => r.to(
        '/TeacherComment/search',
        query: r.paging(['keyword']),
        map: _page(_review),
      ),
    ),
    _Route(
      'GET',
      r'^/TeacherComment/courses$',
      (r) => r.to(
        '/TeacherComment/courses',
        query: r.paging(['keyword']),
        map: _page((item) => item),
      ),
    ),
    _Route(
      'GET',
      r'^/TeacherComment/course/summary$',
      (r) => r.to('/TeacherComment/course/summary', query: r.query),
    ),
    _Route(
      'GET',
      r'^/TeacherComment/course/comments$',
      (r) => r.to(
        '/TeacherComment/course/comments',
        query: r.paging(['courseName']),
        map: _page(_review),
      ),
    ),
    _Route(
      'GET',
      r'^/TeacherComment/summary$',
      (r) => r.to('/TeacherComment/teacher/summary', query: r.query),
    ),
    _Route(
      'POST',
      r'^/TeacherComment$',
      (r) => r.to('/TeacherComment', map: _object(_review)),
    ),
    _Route(
      'PUT',
      r'^/TeacherComment/([^/]+)$',
      (r) => r.to('/TeacherComment/${r[1]}', map: _object(_review)),
    ),

    _Route(
      'GET',
      r'^/Follow/users/([^/]+)/(followers|following)$',
      (r) => r.to(
        '/members/${r[1]}/${r[2]}',
        query: r.paging(),
        map: _page((item) => item),
      ),
    ),
    _Route(
      'POST',
      r'^/Follow/users/([^/]+)$',
      (r) => r.to('/members/${r[1]}/follow'),
    ),
    _Route(
      'GET',
      r'^/Follow/block$',
      (r) => r.to(
        '/members/me/blocks',
        query: r.paging(),
        map: _page((item) => item),
      ),
    ),
    _Route(
      'POST',
      r'^/Follow/block/([^/]+)$',
      (r) => r.to('/members/${r[1]}/block', method: 'PUT'),
    ),
    _Route(
      'DELETE',
      r'^/Follow/block/([^/]+)$',
      (r) => r.to('/members/${r[1]}/block'),
    ),

    _Route(
      'GET',
      r'^/User/public/([^/]+)$',
      (r) => r.to('/members/${r[1]}', map: _object(_profile)),
    ),
    // 西建大沿用旧资料接口，其中含有本人的邮箱与验证状态。
    _Route('GET', r'^/(?:User/profile|Auth/info)$', (r) async {
      if (r.slug == legacySchoolSlug) return null;
      final me = await r.fetch('/v2/s/${r.slug}/Auth/me');
      final role = me['role'] as String?;
      return r.to(
        '/members/${me['memberId']}',
        map: _object((item) => _user(item, role)),
      );
    }),
    _Route('PUT', r'^/User/profile$', (r) {
      final body = r.options.data as JsonMap;
      // 登录标识属于平台账号；只有西建大仍可经旧接口修改。
      final avatar = body['avatar'] as String?;
      final external =
          avatar != null && avatar.isNotEmpty && !avatar.startsWith('/v2/');
      if (r.slug == legacySchoolSlug &&
          (external || body['email'] != null || body['phone'] != null)) {
        return null;
      }
      r.options.data = {
        'name': body['name'],
        'info': body['info'] ?? '',
        'avatar': external ? null : avatar,
      };
      return r.to(
        '/members/me',
        map: _object((item) => _user(item, item['role'] as String?)),
      );
    }),

    // 凭证放在请求头，绑定学校与成员且只能使用一次。
    _Route(
      'POST',
      r'^/File/upload/key$',
      (r) => r.to(
        '/File/upload/ticket',
        map: _object((t) => {'key': t['ticket'], 'expiresIn': t['expiresIn']}),
      ),
    ),
    _Route('POST', r'^/File/upload/presign$', (r) async {
      final ticket =
          r.query['key'] ??
          (await r.fetch(
            '/v2/s/${r.slug}/File/upload/ticket',
            post: true,
          ))['ticket'];
      r.options.headers['X-Upload-Ticket'] = ticket;
      return r.to('/File/upload/presign');
    }),
    _Route(
      'POST',
      r'^/File/upload/confirm$',
      (r) => r.to(
        '/File/upload/confirm',
        map: (data) => [
          for (final item in (data! as List).cast<JsonMap>())
            item['url'] as String,
        ],
      ),
    ),
    _Route('POST', r'^/File/upload/(image|stream)$', (r) async {
      final ticket =
          r.query['key'] ??
          (await r.fetch(
            '/v2/s/${r.slug}/File/upload/ticket',
            post: true,
          ))['ticket'];
      final single = r[1] == 'image';
      r.options.headers['X-Upload-Ticket'] = ticket;
      return r.to(
        '/File/upload',
        map: (data) {
          final urls = [
            for (final item in (data! as List).cast<JsonMap>())
              item['url'] as String,
          ];
          return single ? urls.first : urls;
        },
      );
    }),

    _Route('POST', r'^/Auth/refresh$', (r) => r.to('/Auth/refresh')),
    _Route('POST', r'^/Auth/logout$', (r) => r.to('/Auth/logout')),
  ];

  static Object? _posts(_Request r, String path) =>
      r.to(path, query: r.paging(['keyword', 'tagId']), map: _page(_post));
}

class _Route {
  _Route(this._method, String pattern, this._apply) : pattern = RegExp(pattern);

  final String _method;
  final RegExp pattern;
  final Object? Function(_Request request) _apply;

  String get method => _method == '*' ? 'POST' : _method;

  Future<_Map?> apply(_Request request) async {
    final mapper = _apply(request);
    return (mapper is Future<Object?> ? await mapper : mapper) as _Map?;
  }
}

class _Request {
  _Request(this.options, this.match, this.slug, this._fetch)
    : query = Map.of(options.queryParameters);

  final RequestOptions options;
  final RegExpMatch match;
  final String slug;
  final JsonMap query;
  final Future<JsonMap> Function(String path) _fetch;

  String operator [](int group) => match.group(group)!;

  Future<JsonMap> fetch(String path, {bool post = false}) =>
      _fetch(post ? 'POST $path' : path);

  JsonMap paging([List<String> extra = const []]) {
    Object? read(String name) =>
        query[name] ?? query[name[0].toUpperCase() + name.substring(1)];
    return {
      'page': read('pageIndex') ?? read('page') ?? 1,
      'pageSize': read('pageSize') ?? 20,
      for (final name in extra)
        if (read(name) != null) name: read(name),
    };
  }

  _Map? to(String path, {String? method, JsonMap query = const {}, _Map? map}) {
    options
      ..path = '/v2/s/$slug$path'
      ..queryParameters = Map.of(query);
    if (method != null) options.method = method;
    return map;
  }
}

_Map _object(JsonMap Function(JsonMap item) map) =>
    (data) => map(data! as JsonMap);
_Map _list(JsonMap Function(JsonMap item) map) =>
    (data) => [for (final item in data! as List) map(item as JsonMap)];
_Map _page(JsonMap Function(JsonMap item) map) => (data) {
  final page = data! as JsonMap;
  final total = page['total'] as int,
      index = page['page'] as int,
      size = page['pageSize'] as int;
  final pages = (total / size).ceil();
  return {
    'items': [
      for (final item in page['items'] as List) map(_utc(item as JsonMap)),
    ],
    'totalCount': total,
    'pageIndex': index,
    'pageSize': size,
    'totalPages': pages,
    'hasPreviousPage': index > 1,
    'hasNextPage': index < pages,
  };
};

/// 没有时区的时间按 UTC 处理。
JsonMap _utc(JsonMap item) => {
  for (final MapEntry(:key, :value) in item.entries)
    key: value is String && _naiveTime.hasMatch(value) ? '${value}Z' : value,
};
final _naiveTime = RegExp(r'^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(\.\d+)?$');

/// 界面沿用的角色名；学校角色从不带来平台权限。
String? uiRole(String? role) => switch (role) {
  'SchoolAdmin' => 'Admin',
  'Member' => 'User',
  _ => role,
};

JsonMap _post(JsonMap raw) {
  final item = _utc(raw);
  return {
    ...item,
    'userId': _authorId(item),
    'tag': item['tagId'] == null
        ? item['tag']
        : item['tag'] ??
              {'id': item['tagId'], 'name': item['tagName'], 'isActive': true},
    'aiReason': item['rejectionReason'],
  };
}

JsonMap _comment(JsonMap raw) {
  final item = _utc(raw);
  return {
    ...item,
    'userId': _authorId(item),
    'aiReason': item['rejectionReason'],
  };
}

JsonMap _review(JsonMap raw) {
  final item = _utc(raw);
  return {
    ...item,
    'key': item['id'] ?? item['key'],
    'userId': _authorId(item) ?? '',
    'aiReason': item['rejectionReason'],
    'createdOn': item['createdAt'] ?? item['createdOn'],
  };
}

Object? _authorId(JsonMap item) =>
    (item['author'] as JsonMap?)?['id'] ?? item['userId'];

JsonMap _user(JsonMap raw, String? role) {
  final item = _utc(raw);
  return {
    'id': item['id'],
    'name': item['name'],
    'avatar': item['avatar'],
    'info': item['info'],
    'createdAt': item['joinedAt'],
    'role': uiRole(role),
    'isActive': true,
  };
}

JsonMap _profile(JsonMap raw) {
  final item = _utc(raw);
  final followers = item['followerCount'] ?? 0,
      following = item['followingCount'] ?? 0;
  return {
    ...item,
    'role': uiRole(item['role'] as String?),
    'createdAt': item['joinedAt'],
    'followerCount': followers,
    'followingCount': following,
    'relationshipStatus': item['isFollowing'] == null
        ? null
        : {
            'followerCount': followers,
            'followingCount': following,
            'isFollowing': item['isFollowing'],
            'isFollowedBy': item['isFollowedBy'] ?? false,
            'isBlocked': item['isBlocked'] ?? false,
            'isBlockedBy': false,
          },
  };
}

/// 合同返回平铺评论；父评论不可见时，回复作为顶层显示。
List<JsonMap> commentTree(List<dynamic> list, {required bool byLikes}) {
  final all = [
    for (final item in list)
      {..._comment(item as JsonMap), 'repliedComments': <JsonMap>[]},
  ];
  final byId = {for (final item in all) item['id']: item};
  final roots = <JsonMap>[];
  for (final item in all) {
    final parent = byId[item['parentCommentId']];
    (parent == null ? roots : parent['repliedComments'] as List<JsonMap>).add(
      item,
    );
  }
  int compare(JsonMap a, JsonMap b) {
    final likes = byLikes
        ? (b['likes'] as int).compareTo(a['likes'] as int)
        : 0;
    return likes != 0
        ? likes
        : (b['updatedAt'] as String).compareTo(a['updatedAt'] as String);
  }

  for (final item in all) {
    (item['repliedComments'] as List<JsonMap>).sort(compare);
  }
  return roots..sort(compare);
}
