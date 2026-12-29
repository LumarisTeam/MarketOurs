import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../models/report.dart';
import '../services/report_service.dart';
import '../services/error_messages.dart';

Future<void> showReportSheet(
  BuildContext context, {
  required ReportTargetType targetType,
  required String targetId,
  ReportService? reportService,
}) async {
  ReportReason reason = ReportReason.spamOrAdvertising;
  var submitting = false;
  final description = TextEditingController();
  final service = reportService ?? ReportService();
  final labels = <ReportReason, String>{
    ReportReason.spamOrAdvertising: '垃圾广告',
    ReportReason.fraudOrTransactionRisk: '欺诈/交易风险',
    ReportReason.sexualOrInappropriate: '色情低俗',
    ReportReason.hateOrHarassment: '仇恨/骚扰',
    ReportReason.other: '其他',
  };
  await showMcBottomSheet<void>(
    context: context,
    contentPadding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
    scrollable: true,
    builder: (sheetContext) => StatefulBuilder(
      builder: (context, setState) {
        final isOther = reason == ReportReason.other;
        return Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(
              '举报',
              textAlign: TextAlign.center,
              style: McTextStyles.navTitle(context),
            ),
            const SizedBox(height: McSpacing.md),
            McSection(
              footer: const Text('请选择举报理由，可补充说明。'),
              children: [
                for (final item in ReportReason.values)
                  Semantics(
                    selected: reason == item,
                    child: McListTile(
                      selected: reason == item,
                      title: Text(labels[item]!),
                      trailing: reason == item
                          ? Icon(
                              CupertinoIcons.check_mark,
                              color: context.mc.primary,
                            )
                          : null,
                      onTap: () => setState(() => reason = item),
                    ),
                  ),
              ],
            ),
            const SizedBox(height: McSpacing.md),
            McFormSection(
              header: Text(isOther ? '补充说明（必填）' : '补充说明（选填）'),
              children: [
                McField.text(
                  controller: description,
                  placeholder: isOther ? '请具体描述举报原因' : '可补充更多细节',
                  minLines: 3,
                  maxLines: 5,
                  maxLength: 500,
                ),
              ],
            ),
            const SizedBox(height: McSpacing.md),
            McButton.primary(
              expand: true,
              loading: submitting,
              onPressed: submitting
                  ? null
                  : () async {
                      final trimmed = description.text.trim();
                      if (reason == ReportReason.other && trimmed.isEmpty) {
                        await McFeedback.showError(
                          context,
                          message: '选择“其他”时请填写说明',
                        );
                        return;
                      }
                      setState(() => submitting = true);
                      try {
                        await service.createReport(
                          CreateReportRequest(
                            targetType: targetType,
                            targetId: targetId,
                            reason: reason,
                            description: trimmed.isEmpty ? null : trimmed,
                          ),
                        );
                        if (context.mounted) {
                          Navigator.of(context).pop();
                          await McFeedback.showSuccess(
                            context,
                            message: '举报已提交',
                          );
                        }
                      } catch (error) {
                        if (context.mounted) {
                          setState(() => submitting = false);
                          await McFeedback.showError(
                            context,
                            message: extractErrorFromException(error),
                          );
                        }
                      }
                    },
              child: const Text('提交举报'),
            ),
            const SizedBox(height: McSpacing.sm),
            McButton.secondary(
              expand: true,
              onPressed: submitting ? null : () => Navigator.of(context).pop(),
              child: const Text('取消'),
            ),
          ],
        );
      },
    ),
  );
  description.dispose();
}
