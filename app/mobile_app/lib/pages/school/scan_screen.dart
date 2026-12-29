import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:go_router/go_router.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:mobile_scanner/mobile_scanner.dart';

import '../../school/school_link.dart';
import '../../school/school_strings.dart';

/// 扫描分享二维码；与系统深链使用同一解析与确认流程。
class ScanScreen extends StatefulWidget {
  const ScanScreen({super.key});

  @override
  State<ScanScreen> createState() => _ScanScreenState();
}

class _ScanScreenState extends State<ScanScreen> {
  bool _handled = false;
  bool _invalid = false;

  void _onDetect(BarcodeCapture capture) {
    if (_handled) return;
    final value = capture.barcodes.firstOrNull?.rawValue;
    if (value == null) return;
    final uri = Uri.tryParse(value.trim());
    final link = uri == null || !uri.hasScheme ? null : SchoolLink.parse(uri);
    if (link == null) {
      if (!_invalid) setState(() => _invalid = true);
      return;
    }
    _handled = true;
    context.go(link.landing);
  }

  @override
  Widget build(BuildContext context) {
    final strings = SchoolStrings.of(context);
    return McPlatformViewScope.wrap(
      McPageScaffold.builder(
        title: strings.scan,
        bodyBuilder: (context, padding) => Padding(
          padding: padding,
          child: Column(
            children: [
              Expanded(child: MobileScanner(onDetect: _onDetect)),
              Padding(
                padding: const EdgeInsets.all(McSpacing.md),
                child: Text(_invalid ? strings.scanInvalid : strings.scanHint),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
