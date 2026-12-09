import 'dart:io';

import 'package:material_ui/material_ui.dart' hide Text;

import 'ui_text.dart';
import 'package:open_filex/open_filex.dart';
import 'package:path_provider/path_provider.dart';

import 'api.dart';
import 'format.dart';
import 'theme.dart';
import 'widgets.dart';

/// Lưu tệp vào thư mục tạm của ứng dụng rồi mở bằng ứng dụng phù hợp trên máy.
typedef FileOpener = Future<String?> Function(String name, List<int> bytes);

Future<String?> openWithSystem(String name, List<int> bytes) async {
  final dir = await getTemporaryDirectory();
  // tên tệp lấy từ máy chủ: bỏ mọi ký tự đường dẫn để không ghi ra ngoài thư mục tạm
  final safe = name.replaceAll(RegExp(r'[\\/:*?"<>|\x00-\x1f]'), '_');
  final file = File('${dir.path}/$safe');
  await file.writeAsBytes(bytes, flush: true);
  final result = await OpenFilex.open(file.path);
  return result.type == ResultType.done ? null : 'Máy chưa có ứng dụng mở được tệp này (${result.message}).';
}

String sizeLabel(num bytes) {
  if (bytes >= 1024 * 1024) return '${(bytes / 1024 / 1024).toStringAsFixed(1).replaceAll('.', ',')} MB';
  return '${(bytes / 1024).ceil()} KB';
}

/// Danh sách tệp đính kèm của một hồ sơ; chỉ hiện khi có tệp (quyền xem theo đúng quy tắc của web).
class AttachmentsSection extends StatefulWidget {
  const AttachmentsSection(
      {super.key, required this.api, required this.type, required this.id, this.opener = openWithSystem});
  final Api api;
  final String type;
  final int id;
  final FileOpener opener;

  @override
  State<AttachmentsSection> createState() => _AttachmentsSectionState();
}

class _AttachmentsSectionState extends State<AttachmentsSection> {
  List<Map<String, dynamic>> _items = const [];
  int? _opening;

  @override
  void initState() {
    super.initState();
    widget.api.attachments(widget.type, widget.id).then((items) {
      if (mounted) setState(() => _items = items);
    }).catchError((_) {
      // không lấy được danh sách tệp thì bỏ qua phần này, hồ sơ vẫn xem được
    });
  }

  Future<void> _open(Map<String, dynamic> a) async {
    if (_opening != null) return;
    setState(() => _opening = a['id'] as int);
    String? problem;
    try {
      problem = await widget.opener(a['name'] as String, await widget.api.download(a['id'] as int));
    } on ApiException catch (e) {
      problem = e.message;
    } catch (e) {
      problem = 'Không mở được tệp.';
    }
    if (!mounted) return;
    setState(() => _opening = null);
    if (problem != null) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(problem)));
  }

  @override
  Widget build(BuildContext context) {
    if (_items.isEmpty) return const SizedBox.shrink();
    return Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
      SectionTitle('Tệp đính kèm (${_items.length})'),
      Card(
        child: Column(children: [
          for (final (n, a) in _items.indexed) ...[
            if (n > 0) const Divider(),
            ListTile(
              key: Key('attachment${a['id']}'),
              leading: const IconBubble(Icons.attach_file, size: 38),
              title: Text(a['name'] as String, maxLines: 2, overflow: TextOverflow.ellipsis),
              subtitle: Text([
                sizeLabel(a['size'] as num),
                day(a['uploaded'] as String?),
                if (a['note'] != null) a['note'] as String
              ].join(' · ')),
              trailing: _opening == a['id']
                  ? const SizedBox(width: 20, height: 20, child: CircularProgressIndicator(strokeWidth: 2))
                  : const Icon(Icons.download_outlined, color: AppColors.brand),
              onTap: () => _open(a),
            ),
          ],
        ]),
      ),
    ]);
  }
}
