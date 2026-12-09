import 'package:flutter/services.dart';

import 'format.dart';
import 'l10n.dart';
import 'widgets.dart';

/// Chia sẻ một đoạn văn bản (qua hộp chọn ứng dụng của máy).
abstract class Sharer {
  Future<void> text(String text, {String? subject});
}

class PlatformSharer implements Sharer {
  const PlatformSharer();
  static const _channel = MethodChannel('vn.eprocurement/share');
  @override
  Future<void> text(String text, {String? subject}) => _channel.invokeMethod('text', {'text': text, 'subject': subject});
}

/// Trang web của một chứng từ (để người nhận mở bằng máy tính); hợp đồng chỉ có trang chờ duyệt chung.
String webPath(String type, int id) => switch (type) {
      'pr' => '/PurchaseRequests/Details/$id',
      'po' => '/PurchaseOrders/Details/$id',
      'rfq' => '/Rfqs/Details/$id',
      'da' => '/DirectAwards/Details/$id',
      'tender-plan' || 'tender-result' => '/Tenders/Details/$id',
      'selection-plan' => '/SelectionPlans/Details/$id',
      'prequalification' => '/Prequalifications/Details/$id',
      'payment' => '/Payments/Details/$id',
      'invoice' => '/Invoices/Details/$id',
      'bank-change' => '/VendorBankChanges/Details/$id',
      'plan' => '/Plans/Details/$id',
      _ => '/Approvals',
    };

/// Nội dung chia sẻ: chỉ tên, số, số tiền, trạng thái và liên kết – không kèm chi tiết hay tệp, người nhận phải đăng nhập web mới xem được.
String shareText(String server, String type, int id, Map<String, dynamic> doc) {
  final kind = tr(DocumentKind.of(type).label);
  final lines = [
    '$kind ${doc['number'] ?? ''}'.trim(),
    if (doc['title'] != null) doc['title'] as String,
    if (doc['amount'] != null) tr('Số tiền: ${money(doc['amount'] as num?)}'),
    if (doc['status'] != null) tr('Trạng thái: ${doc['status']}'),
    '$server${webPath(type, id)}',
  ];
  return lines.join('\n');
}
