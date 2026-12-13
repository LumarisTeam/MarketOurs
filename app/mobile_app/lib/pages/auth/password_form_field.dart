import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:luamris_ui/luamris_ui.dart';

class PasswordFormField extends StatelessWidget {
  const PasswordFormField({
    super.key,
    this.controller,
    this.label,
    this.placeholder,
    this.helper,
    this.prefix,
    this.validator,
    this.onFieldSubmitted,
    this.onChanged,
    this.textInputAction,
    this.maxLength,
    this.labelWidth,
    this.style,
  });

  final TextEditingController? controller;
  final String? label;
  final String? placeholder;
  final String? helper;
  final Widget? prefix;
  final FormFieldValidator<String>? validator;
  final ValueChanged<String>? onFieldSubmitted;
  final ValueChanged<String>? onChanged;
  final TextInputAction? textInputAction;
  final int? maxLength;
  final double? labelWidth;
  final McFieldStyle? style;

  @override
  Widget build(BuildContext context) {
    return McField.password(
      controller: controller,
      label: label,
      placeholder: placeholder,
      helper: helper,
      prefix: prefix,
      validator: validator,
      onFieldSubmitted: onFieldSubmitted,
      onChanged: onChanged,
      textInputAction: textInputAction,
      maxLength: maxLength,
      labelWidth: labelWidth,
      style: style,
    );
  }
}
