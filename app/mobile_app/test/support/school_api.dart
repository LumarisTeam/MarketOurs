import 'dart:async';
import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';

/// 按 docs/multi-school/m3-api-contract.md 实现的内存接口。只有合成数据，不经过网络。
class FakeSchoolApi implements HttpClientAdapter {
  final requests = <SentRequest>[];
  final schools = <String, Map<String, dynamic>>{};
  final accounts = <String, FakeAccount>{};
  final members = <String, FakeMember>{};
  final sessions = <String, FakeSession>{};
  final posts = <String, Map<String, dynamic>>{};
  final comments = <String, Map<String, dynamic>>{};
  final reports = <Map<String, dynamic>>[];
  final notifications = <Map<String, dynamic>>[];
  final files = <String, String>{};
  final tickets = <String, String>{};
  final flows = <String, Map<String, dynamic>>{};
  final transfers = <Map<String, dynamic>>[];
  final holds = <RegExp, Completer<void>>{};
  final devices = <String, String>{};
  bool offline = false;
  int refreshStatus = 0;
  Duration tokenLifetime = const Duration(minutes: 20);
  int _next = 0;

  static final pixel = base64Decode(
    'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==',
  );

  String id(String kind) => '$kind-${++_next}';

  void addSchool(
    String slug,
    String name, {
    String joinPolicy = 'Open',
    String readPolicy = 'Public',
    bool teacherReviews = true,
    bool hotList = true,
    bool postReviewRequired = false,
  }) => schools[slug] = {
    'slug': slug,
    'name': name,
    'description': '',
    'region': '',
    'logoUrl': null,
    'status': 'Active',
    'joinPolicy': joinPolicy,
    'readPolicy': readPolicy,
    'features': {
      'teacherReviews': teacherReviews,
      'postReviewRequired': postReviewRequired,
      'hotList': hotList,
    },
  };

  FakeAccount addAccount(String login) =>
      accounts[login] = FakeAccount(id('account'), login);

  FakeMember addMember(
    String slug,
    FakeAccount account, {
    String role = 'Member',
    String? name,
  }) {
    final member = FakeMember(
      id('member'),
      slug,
      account.id,
      name ?? account.login.split('@').first,
      role,
    );
    return members[member.id] = member;
  }

  Map<String, dynamic> addPost(
    String slug,
    FakeMember author,
    String title, {
    bool isReview = true,
    List<String> images = const [],
  }) {
    final postId = id('post');
    return posts[postId] = {
      'id': postId,
      'slug': slug,
      'authorId': author.id,
      'title': title,
      'content': '$title 正文',
      'images': images,
      'isReview': isReview,
      'likes': <String>{},
      'createdAt': '2026-12-01T08:00:00',
      'updatedAt': '2026-12-01T08:00:00',
    };
  }

  String addFile(String slug) {
    final fileId = id('file');
    files[fileId] = slug;
    return '/v2/s/$slug/File/$fileId';
  }

  Map<String, dynamic> issue(
    FakeAccount account,
    FakeMember? member,
    String device,
  ) {
    final session = FakeSession(id('session'), account, member, device)
      ..refresh = id('refresh');
    sessions[session.id] = session;
    return _tokens(session);
  }

  Map<String, dynamic> _tokens(FakeSession session) {
    String part(Object value) =>
        base64Url.encode(utf8.encode(jsonEncode(value))).replaceAll('=', '');
    final expiry =
        DateTime.now().add(tokenLifetime).millisecondsSinceEpoch ~/ 1000;
    return {
      'accessToken':
          '${part({'alg': 'none'})}.${part({'sid': session.id, 'exp': expiry, 'n': ++_next})}.synthetic',
      'refreshToken': session.refresh,
    };
  }

  FakeSession? _sessionOf(String? header, {bool ignoreValidity = false}) {
    if (header == null || !header.startsWith('Bearer ')) return null;
    final claims = jsonDecode(
      utf8.decode(
        base64Url.decode(
          base64Url.normalize(header.substring(7).split('.')[1]),
        ),
      ),
    ) as Map;
    final session = sessions[claims['sid']];
    if (ignoreValidity) return session;
    final valid =
        (claims['exp'] as int) * 1000 > DateTime.now().millisecondsSinceEpoch;
    return session != null && !session.revoked && valid ? session : null;
  }

  Completer<void> hold(RegExp pattern) => holds[pattern] = Completer<void>();

  @override
  void close({bool force = false}) {}

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    if (requestStream != null) await requestStream.drain<void>();
    final header = options.headers['Authorization'] as String?;
    final owner = _sessionOf(header, ignoreValidity: true);
    final sent = SentRequest(
      options.method,
      options.uri.path,
      options.uri.query,
      Map.of(options.headers),
      owner?.member?.slug ?? (owner == null ? null : 'account'),
    );
    requests.add(sent);
    if (offline) {
      throw DioException.connectionError(
        requestOptions: options,
        reason: 'offline',
      );
    }
    var status = 200;
    Object? data;
    var errorCode = 0;
    try {
      data = _route(
        options.method,
        options.uri,
        options.data,
        _sessionOf(header),
        options.headers,
      );
    } on _Failure catch (failure) {
      status = failure.status;
      errorCode = failure.code;
    }
    sent.status = status;
    for (final entry in holds.entries.toList()) {
      if (!entry.key.hasMatch('${options.method} ${options.uri.path}')) {
        continue;
      }
      sent.isHeld = true;
      await Future.any([entry.value.future, ?cancelFuture]);
    }
    if (data is Uint8List) {
      return ResponseBody.fromBytes(
        data,
        status,
        headers: {
          'content-type': ['image/png'],
        },
      );
    }
    return ResponseBody.fromString(
      jsonEncode({
        'code': status,
        'errorCode': errorCode,
        'errorName': '',
        'message': 'server text',
        'detail': null,
        'data': data,
        'requestId': 'r',
        'timestamp': '2026-12-01T08:00:00Z',
      }),
      status,
      headers: {
        Headers.contentTypeHeader: [Headers.jsonContentType],
      },
    );
  }

  Never _fail(int status, int code) => throw _Failure(status, code);

  Map<String, dynamic> _outcome(
    String slug,
    FakeAccount account,
    String device,
  ) {
    final member = members.values
        .where((m) => m.accountId == account.id && m.status != 'Left')
        .firstOrNull;
    if (member != null && member.slug == slug) {
      if (member.status == 'Suspended') _fail(403, 5103);
      return {
        'status': 'Authenticated',
        'tokens': issue(account, member, device),
        'memberId': member.id,
      };
    }
    if (member != null) {
      return {
        'status': 'BoundElsewhere',
        'tokens': null,
        'currentSchool': {
          'slug': member.slug,
          'name': schools[member.slug]!['name'],
        },
      };
    }
    final ticket = id('ticket');
    flows[ticket] = {'kind': 'enroll', 'slug': slug, 'account': account};
    return {
      'status': 'EnrollmentRequired',
      'tokens': null,
      'ticket': ticket,
      'joinPolicy': schools[slug]!['joinPolicy'],
    };
  }

  Map<String, dynamic> _refresh(Map<String, dynamic> body, String? slug) {
    if (refreshStatus != 0) _fail(refreshStatus, 8002);
    final session = sessions.values
        .where((s) => !s.revoked && s.refresh == body['refreshToken'])
        .firstOrNull;
    if (session == null ||
        session.member?.slug != slug ||
        session.device != body['deviceType']) {
      _fail(401, 2004);
    }
    session.refresh = id('refresh');
    return _tokens(session);
  }

  Map<String, dynamic> _takeFlow(
    String kind,
    Map<String, dynamic> body,
    String? slug,
  ) {
    final flow = flows[body['flowId']];
    if (flow == null ||
        flow['kind'] != kind ||
        flow['slug'] != slug ||
        flow['login'] != body['account'] ||
        body['code'] != '123456') {
      _fail(400, 2008);
    }
    flows.remove(body['flowId']);
    return flow;
  }

  Object? _route(
    String method,
    Uri uri,
    Object? raw,
    FakeSession? session,
    Map<String, dynamic> headers,
  ) {
    final path = uri.path, on = '$method $path';
    final body = raw is Map<String, dynamic> ? raw : const <String, dynamic>{};
    if (on == 'GET /v2/auth/external-providers') return <String>[];
    if (on == 'GET /v2/schools') {
      return schools.values.where((s) => s['status'] == 'Active').toList();
    }
    if (on == 'POST /v2/account/login') {
      final account = accounts[body['account']];
      if (account == null || account.password != body['password']) {
        _fail(401, 2005);
      }
      return issue(account, null, body['deviceType'] as String);
    }
    if (on == 'POST /v2/account/password/forgot') {
      return {'flowId': _flow('reset', null, body)};
    }
    if (on == 'POST /v2/account/password/reset') {
      accounts[_takeFlow('reset', body, null)['login']]!.password =
          body['newPassword'] as String;
      return null;
    }
    if (path.startsWith('/v2/account')) {
      return _account(on.replaceFirst('/v2/account', ''), body, session);
    }
    final match = RegExp(r'^/v2/s/([^/]+)(/.*)$').firstMatch(path);
    if (match != null) {
      return _school(
        method,
        match[1]!,
        match[2]!,
        uri.queryParameters,
        body,
        session,
        headers,
      );
    }
    _fail(404, 1101);
  }

  String _flow(String kind, String? slug, Map<String, dynamic> body) {
    if ((kind == 'register' || kind == 'login') &&
        body['captchaToken'] == null) {
      _fail(400, 2008);
    }
    final flowId = id('flow');
    flows[flowId] = {
      'kind': kind,
      'slug': slug,
      'login': body['account'],
      'name': body['name'],
      'password': body['password'],
    };
    return flowId;
  }

  Object? _account(String on, Map<String, dynamic> body, FakeSession? session) {
    if (session == null) _fail(401, 2000);
    final member = members.values
        .where((m) => m.accountId == session.account.id && m.status != 'Left')
        .firstOrNull;
    String? maskEmail(String value) {
      final at = value.indexOf('@');
      if (at <= 0) return null;
      final local = value.substring(0, at);
      final prefix = local.substring(
        0,
        local.length <= 2 ? local.length - 1 : 2,
      );
      return '$prefix****${value.substring(at)}';
    }

    String? maskPhone(String value) {
      if (value.length <= 4) return '****';
      if (value.length < 8) {
        return '${value.substring(0, 1)}****${value.substring(value.length - 1)}';
      }
      return '${value.substring(0, 3)}****${value.substring(value.length - 4)}';
    }

    switch (on) {
      case 'GET ':
        return {
          'currentSchool': member == null
              ? null
              : {'slug': member.slug, 'name': schools[member.slug]!['name']},
          'memberStatus': member?.status,
          'identities': <String>[],
          'maskedEmail': session.account.login.contains('@')
              ? maskEmail(session.account.login)
              : null,
          'maskedPhone': session.account.phone == null
              ? null
              : maskPhone(session.account.phone!),
        };
      case 'PUT /password':
        if (body['oldPassword'] != session.account.password) {
          _fail(400, 3005);
        }
        final next = body['newPassword'] as String? ?? '';
        if (next.length < 6 || next.length > 128) _fail(400, 1003);
        session.account.password = next;
        for (final other in sessions.values) {
          if (other.account.id == session.account.id && other != session) {
            other.revoked = true;
          }
        }
        return null;
      case 'POST /contact/send-code':
        return {'flowId': _flow('contact', null, body)};
      case 'POST /contact':
        _takeFlow('contact', body, null);
        final contact = body['contact'] as String;
        if (contact.contains('@')) {
          accounts.remove(session.account.login);
          session.account.login = contact;
          accounts[contact] = session.account;
        } else {
          session.account.phone = contact;
        }
        return null;
      case 'GET /transfers':
        return transfers
            .where((t) => t['accountId'] == session.account.id)
            .toList();
      case 'POST /transfers':
        if (body['confirmed'] != true) _fail(400, 1003);
        transfers.add({
          'id': id('transfer'),
          'accountId': session.account.id,
          'status': 'Pending',
          'reason': body['reason'],
          'targetSlug': body['targetSlug'],
          'decisionReason': null,
        });
        return transfers.last;
      case 'POST /leave':
        member!.status = 'Left';
        for (final s in sessions.values.where((s) => s.member == member)) {
          s.revoked = true;
        }
        return null;
    }
    _fail(404, 1101);
  }

  Object? _school(
    String method,
    String slug,
    String path,
    Map<String, String> query,
    Map<String, dynamic> body,
    FakeSession? session,
    Map<String, dynamic> headers,
  ) {
    final school = schools[slug], on = '$method $path';
    if (school == null || school['status'] == 'Draft') _fail(404, 5100);
    if (school['status'] == 'Suspended') _fail(403, 5101);
    final own = session?.member;
    final me = own != null && own.slug == slug && own.status == 'Active'
        ? own
        : null;
    FakeMember need() =>
        me ?? (session == null ? _fail(401, 2000) : _fail(403, 5102));
    void readable() {
      if (school['readPolicy'] != 'Public') need();
    }

    bool isModerator() => me != null && me.role != 'Member';
    Map<String, dynamic> card(Object? memberId) => {
      'id': memberId,
      'name': members[memberId]!.name,
      'avatar': members[memberId]!.avatar,
    };
    Map<String, dynamic> post(Map<String, dynamic> p) => {
      'id': p['id'],
      'title': p['title'],
      'content': p['content'],
      'images': p['images'],
      'author': card(p['authorId']),
      'tagId': null,
      'tagName': null,
      'likes': (p['likes'] as Set).length,
      'dislikes': 0,
      'watch': 0,
      'isReview': p['isReview'],
      'createdAt': p['createdAt'],
      'updatedAt': p['updatedAt'],
      'isLiked': me == null ? null : (p['likes'] as Set).contains(me.id),
      'isDisliked': me == null ? null : false,
      'rejectionReason': null,
    };
    Map<String, dynamic> comment(Map<String, dynamic> c) =>
        {...c, 'author': card(c['authorId'])}..remove('slug');
    Map<String, dynamic> paged(List<Object?> items) {
      final page = int.parse(query['page'] ?? '1'),
          size = int.parse(query['pageSize'] ?? '20');
      return {
        'items': items.skip((page - 1) * size).take(size).toList(),
        'total': items.length,
        'page': page,
        'pageSize': size,
      };
    }

    Map<String, dynamic> find(String postId) {
      final p = posts[postId];
      final visible =
          p != null &&
          p['slug'] == slug &&
          (school['readPolicy'] == 'Public' || me != null) &&
          (p['isReview'] == true ||
              isModerator() ||
              (me != null && p['authorId'] == me.id));
      return visible ? p : _fail(404, 4000);
    }

    void notify(
      String memberId,
      int type,
      String target,
      Map<String, dynamic> params,
    ) => notifications.add({
      'id': id('notice'),
      'userId': memberId,
      'title': '',
      'content': '',
      'type': type,
      'targetId': target,
      'params': params,
      'isRead': false,
      'createdAt': '2026-12-01T08:00:00',
    });

    switch (on) {
      case 'GET /info':
        return school;
      case 'POST /Auth/login':
        final account = accounts[body['account']];
        if (account == null || account.password != body['password']) {
          _fail(401, 2005);
        }
        return _outcome(slug, account, body['deviceType'] as String);
      case 'POST /Auth/register':
        return {'flowId': _flow('register', slug, body)};
      case 'POST /Auth/register/verify':
        final flow = _takeFlow('register', body, slug);
        final account =
            accounts[flow['login']] ?? addAccount(flow['login'] as String);
        account
          ..password = flow['password'] as String
          ..name = flow['name'] as String?;
        return _outcome(slug, account, body['deviceType'] as String);
      case 'POST /Auth/exchange':
        final flow = flows.remove(body['code']);
        if (flow == null || flow['kind'] != 'oauth' || flow['slug'] != slug) {
          _fail(401, 2006);
        }
        return _outcome(
          slug,
          flow['account'] as FakeAccount,
          body['deviceType'] as String,
        );
      case 'POST /Auth/refresh':
        return _refresh(body, slug);
      case 'POST /Auth/logout':
        need();
        session!.revoked = true;
        devices.remove(session.id);
        return null;
      case 'GET /Auth/me':
        return {'schoolSlug': slug, 'memberId': need().id, 'role': me!.role};
      case 'POST /memberships/confirm':
        final flow = flows[body['ticket']];
        if (flow == null || flow['slug'] != slug) _fail(400, 2008);
        if (school['joinPolicy'] == 'Invite' &&
            body['inviteCode'] != 'join-code') {
          _fail(403, 5106);
        }
        flows.remove(body['ticket']);
        final account = flow['account'] as FakeAccount;
        addMember(slug, account, name: account.name);
        return _outcome(slug, account, body['deviceType'] as String);
      case 'GET /Post':
        readable();
        return paged([
          for (final p in posts.values)
            if (p['slug'] == slug && p['isReview'] == true) post(p),
        ]);
      case 'GET /Post/hot':
        if (school['features']['hotList'] != true) _fail(404, 5111);
        return <Object>[];
      case 'POST /Post':
        final author = need();
        final created = addPost(
          slug,
          author,
          body['title'] as String,
          isReview: school['features']['postReviewRequired'] != true,
          images: (body['images'] as List? ?? const []).cast<String>(),
        );
        created['content'] = body['content'];
        return post(created);
      case 'POST /Comment':
        final author = need(), target = find(body['postId'] as String);
        final created = {
          'id': id('comment'),
          'slug': slug,
          'postId': target['id'],
          'parentCommentId': body['parentCommentId'],
          'authorId': author.id,
          'content': body['content'],
          'images': body['images'] ?? <String>[],
          'likes': 0,
          'dislikes': 0,
          'isReview': true,
          'createdAt': '2026-12-01T09:00:00',
          'updatedAt': '2026-12-01T09:00:00',
          'isLiked': false,
          'isDisliked': false,
          'rejectionReason': null,
        };
        comments[created['id'] as String] = created;
        if (target['authorId'] != author.id) {
          notify(target['authorId'] as String, 1, target['id'] as String, {
            r'$type': 'postReply',
            'commenterName': author.name,
            'bodySnippet': created['content'],
          });
        }
        return comment(created);
      case 'POST /Report':
        final reporter = need();
        if (reports.any(
          (r) =>
              r['targetId'] == body['targetId'] &&
              r['reporterUserId'] == reporter.id,
        )) {
          _fail(409, 4201);
        }
        reports.add({
          ...body,
          'id': id('report'),
          'slug': slug,
          'reporterUserId': reporter.id,
          'status': 0,
        });
        return reports.last;
      case 'GET /PostTag':
        readable();
        return <Object>[];
      case 'GET /Notification':
        need();
        return paged(
          notifications
              .where((n) => n['userId'] == me!.id)
              .toList()
              .reversed
              .toList(),
        );
      case 'GET /Notification/unread-count':
        need();
        return notifications
            .where((n) => n['userId'] == me!.id && n['isRead'] == false)
            .length;
      case 'PUT /Notification/device':
        need();
        devices[session!.id] = body['token'] as String;
        return null;
      case 'POST /File/upload/ticket':
        final ticket = id('upload');
        tickets[ticket] = need().id;
        return {'ticket': ticket, 'expiresIn': 600, 'maxFiles': 9};
      case 'POST /File/upload':
        if (tickets.remove(headers['X-Upload-Ticket']) != need().id ||
            query.isNotEmpty) {
          _fail(403, 1105);
        }
        return [
          {'id': 'f', 'url': addFile(slug)},
        ];
      case 'PUT /members/me':
        final member = need();
        final name = body['name'];
        if (name is String && name.trim().isNotEmpty) member.name = name.trim();
        if (body['info'] is String) member.info = body['info'] as String;
        return {
          ...card(me!.id),
          'info': member.info,
          'role': me.role,
          'joinedAt': '2026-12-01T08:00:00',
        };
    }

    var match = RegExp(r'^/Post/([^/]+)(/comments|/review|/like)?$')
        .firstMatch(path);
    if (match != null) {
      final target = find(match[1]!);
      switch (match[2]) {
        case null:
          return post(target);
        case '/comments':
          return [
            for (final c in comments.values)
              if (c['postId'] == target['id']) comment(c),
          ];
        case '/like':
          (target['likes'] as Set<String>).add(need().id);
          return {
            'isLiked': true,
            'isDisliked': false,
            'likeCount': (target['likes'] as Set).length,
            'dislikeCount': 0,
          };
        case '/review':
          if (need().role == 'Member') _fail(403, 2100);
          target['isReview'] = body['approved'];
          notify(target['authorId'] as String, 4, target['id'] as String, {
            r'$type': 'review',
            'entityType': 'post',
            'name': target['title'],
            'approved': body['approved'],
            'reason': body['reason'],
          });
          return post(target);
      }
    }
    match = RegExp(r'^/members/([^/]+)$').firstMatch(path);
    if (match != null) {
      final member = members[match[1]];
      if (member == null || member.slug != slug) _fail(404, 3000);
      return {
        ...card(member.id),
        if (me != null) ...{
          'info': '',
          'role': member.role,
          'joinedAt': '2026-12-01T08:00:00',
          'postCount': 0,
          'followerCount': 0,
          'followingCount': 0,
        },
      };
    }
    match = RegExp(r'^/File/([^/]+)$').firstMatch(path);
    if (match != null) {
      if (files[match[1]] != slug ||
          (school['readPolicy'] != 'Public' && me == null)) {
        _fail(404, 6000);
      }
      return pixel;
    }
    _fail(404, 1101);
  }
}

class SentRequest {
  SentRequest(
    this.method,
    this.path,
    this.query,
    this.headers,
    this.tokenOwner,
  );

  final String method;
  final String path;
  final String query;
  final Map<String, dynamic> headers;

  /// 所带令牌属于哪所学校；`account` 为平台账号，null 为未携带。
  final String? tokenOwner;
  int status = 0;
  bool isHeld = false;

  @override
  String toString() => '$method $path [$tokenOwner] $status';
}

class FakeAccount {
  FakeAccount(this.id, this.login);

  final String id;
  String login;
  String password = 'Passw0rd';
  String? name;
  String? phone;
}

class FakeMember {
  FakeMember(this.id, this.slug, this.accountId, this.name, this.role);

  final String id;
  final String slug;
  final String accountId;
  String name;
  final String role;
  String avatar = '';
  String info = '';
  String status = 'Active';
}

class FakeSession {
  FakeSession(this.id, this.account, this.member, this.device);

  final String id;
  final FakeAccount account;
  final FakeMember? member;
  final String device;
  late String refresh;
  bool revoked = false;
}

class _Failure implements Exception {
  const _Failure(this.status, this.code);

  final int status;
  final int code;
}
