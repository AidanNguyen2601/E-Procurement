import 'package:material_ui/material_ui.dart';

import 'api.dart';
import 'format.dart';
import 'theme.dart';

/// Tải dữ liệu, hiện vòng xoay / lỗi kèm nút thử lại, kéo xuống để tải lại.
class Loader<T> extends StatefulWidget {
  const Loader({super.key, required this.load, required this.builder});
  final Future<T> Function() load;
  final List<Widget> Function(BuildContext context, T data, Future<void> Function() reload) builder;

  @override
  State<Loader<T>> createState() => _LoaderState<T>();
}

class _LoaderState<T> extends State<Loader<T>> {
  late Future<T> _future = widget.load();

  Future<void> _reload() async {
    final next = widget.load();
    setState(() {
      _future = next;
    });
    try {
      await next;
    } catch (_) {
      // lỗi đã hiện trên màn hình
    }
  }

  @override
  Widget build(BuildContext context) {
    return FutureBuilder<T>(
      future: _future,
      builder: (context, snapshot) {
        if (snapshot.connectionState != ConnectionState.done) {
          return const Center(child: CircularProgressIndicator());
        }
        if (snapshot.hasError) {
          return ErrorState(message: '${snapshot.error}', retry: _reload);
        }
        return RefreshIndicator(
          onRefresh: _reload,
          child: ListView(
            physics: const AlwaysScrollableScrollPhysics(),
            padding: const EdgeInsets.fromLTRB(16, 12, 16, 24),
            children: widget.builder(context, snapshot.data as T, _reload),
          ),
        );
      },
    );
  }
}

class ErrorState extends StatelessWidget {
  const ErrorState({super.key, required this.message, required this.retry});
  final String message;
  final VoidCallback retry;

  @override
  Widget build(BuildContext context) => Center(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(32),
          child: Column(mainAxisSize: MainAxisSize.min, children: [
            const IconBubble(Icons.cloud_off_outlined, color: AppColors.danger, size: 64),
            const SizedBox(height: 16),
            Text(message, textAlign: TextAlign.center),
            const SizedBox(height: 16),
            FilledButton(onPressed: retry, child: const Text('Thử lại')),
          ]),
        ),
      );
}

class SectionTitle extends StatelessWidget {
  const SectionTitle(this.text, {super.key});
  final String text;
  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.fromLTRB(2, 14, 2, 10),
        child: Text(text, style: const TextStyle(fontSize: 15, fontWeight: FontWeight.w700)),
      );
}

class Empty extends StatelessWidget {
  const Empty(this.text, {super.key, this.icon = Icons.inbox_outlined});
  final String text;
  final IconData icon;
  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.symmetric(vertical: 36, horizontal: 24),
        child: Column(children: [
          IconBubble(icon, color: AppColors.muted, size: 64),
          const SizedBox(height: 12),
          Text(text, textAlign: TextAlign.center, style: const TextStyle(color: AppColors.muted)),
        ]),
      );
}

/// Biểu tượng trên nền cùng màu nhạt.
class IconBubble extends StatelessWidget {
  const IconBubble(this.icon, {super.key, this.color = AppColors.brand, this.size = 44});
  final IconData icon;
  final Color color;
  final double size;

  @override
  Widget build(BuildContext context) => Container(
        width: size,
        height: size,
        decoration:
            BoxDecoration(color: color.withValues(alpha: 0.11), borderRadius: BorderRadius.circular(size * 0.3)),
        child: Icon(icon, color: color, size: size * 0.52),
      );
}

/// Nhãn nhỏ bo tròn: loại hồ sơ, trạng thái, mức khẩn.
class Pill extends StatelessWidget {
  const Pill(this.text, {super.key, this.color = AppColors.brand, this.solid = false});
  final String text;
  final Color color;
  final bool solid;

  @override
  Widget build(BuildContext context) => Container(
        padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 3),
        decoration: BoxDecoration(
            color: solid ? color : color.withValues(alpha: 0.11), borderRadius: BorderRadius.circular(999)),
        child: Text(text,
            style: TextStyle(fontSize: 11.5, fontWeight: FontWeight.w600, color: solid ? Colors.white : color)),
      );
}

/// Cách hiện của từng loại hồ sơ.
class DocumentKind {
  const DocumentKind(this.label, this.icon, this.color);
  final String label;
  final IconData icon;
  final Color color;

  static const _kinds = {
    'pr': DocumentKind('Đề nghị mua', Icons.assignment_outlined, AppColors.brand),
    'po': DocumentKind('Đơn hàng', Icons.local_shipping_outlined, Color(0xFF0E7C86)),
    'rfq': DocumentKind('Chào giá', Icons.request_quote_outlined, Color(0xFFC2620C)),
    'da': DocumentKind('Chỉ định thầu', Icons.how_to_reg_outlined, Color(0xFF8B3FC9)),
    'tender-plan': DocumentKind('Kế hoạch thầu', Icons.gavel_outlined, AppColors.info),
    'tender-result': DocumentKind('Kết quả thầu', Icons.emoji_events_outlined, AppColors.success),
    'selection-plan': DocumentKind('KHLCNT', Icons.event_note_outlined, Color(0xFF8A5A2B)),
    'prequalification': DocumentKind('Sơ tuyển', Icons.verified_outlined, Color(0xFF0369A1)),
    'price-list': DocumentKind('Bảng giá', Icons.sell_outlined, Color(0xFFBE185D)),
  };

  static DocumentKind of(String? type) =>
      _kinds[type] ?? const DocumentKind('Hồ sơ', Icons.description_outlined, AppColors.muted);
}

/// Màu theo chữ trạng thái do máy chủ gửi.
Color statusColor(String? status) {
  final s = (status ?? '').toLowerCase();
  if (s.contains('từ chối') || s.contains('hủy') || s.contains('trả lại')) return AppColors.danger;
  if (s.contains('chờ')) return AppColors.warning;
  if (s.contains('nháp')) return AppColors.muted;
  if (s.contains('đã duyệt') || s.contains('phê duyệt') || s.contains('hoàn') || s.contains('đã có kết quả')) {
    return AppColors.success;
  }
  return AppColors.info;
}

/// Dải báo khi đang xem dữ liệu đã lưu vì mất mạng.
class StaleBanner extends StatelessWidget {
  const StaleBanner({super.key, required this.api, this.onRetry});
  final Api api;
  final VoidCallback? onRetry;

  @override
  Widget build(BuildContext context) => ValueListenableBuilder<DateTime?>(
        valueListenable: api.staleSince,
        builder: (context, at, _) => at == null
            ? const SizedBox.shrink()
            : Material(
                color: AppColors.warning.withValues(alpha: 0.14),
                child: Padding(
                  padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
                  child: Row(children: [
                    const Icon(Icons.cloud_off_outlined, size: 18, color: AppColors.warning),
                    const SizedBox(width: 8),
                    Expanded(
                      child: Text('Đang ngoại tuyến – dữ liệu lúc ${dayTime(at.toIso8601String())}',
                          style:
                              const TextStyle(fontSize: 12.5, color: AppColors.warning, fontWeight: FontWeight.w600)),
                    ),
                    if (onRetry != null) TextButton(style: TextButton.styleFrom(foregroundColor: AppColors.warning), onPressed: onRetry, child: const Text('Thử lại')),
                  ]),
                ),
              ),
      );
}
