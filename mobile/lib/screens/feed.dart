import '../l10n.dart';
import 'package:material_ui/material_ui.dart' hide Text;

import '../ui_text.dart';

import '../theme.dart';
import '../widgets.dart';

/// Bộ lọc chọn một: nhãn + điều kiện.
class FeedFilter {
  const FeedFilter(this.label, this.test);
  final String label;
  final bool Function(Map<String, dynamic>) test;
}

/// Cách sắp xếp: nhãn + so sánh.
class FeedSort {
  const FeedSort(this.label, this.compare);
  final String label;
  final int Function(Map<String, dynamic>, Map<String, dynamic>) compare;
}

/// Trạng thái chọn nhiều, đưa cho [Feed.itemBuilder].
class FeedItemState {
  const FeedItemState({required this.selecting, required this.selected, required this.toggle, required this.reload});
  final bool selecting;
  final bool selected;
  final VoidCallback toggle;
  final Future<void> Function() reload;
}

/// Danh sách có tìm kiếm, lọc, sắp xếp, "tải thêm" và (tùy chọn) chọn nhiều.
/// Dữ liệu được xin theo số dòng [pageSize] × số lần "tải thêm"; lọc và sắp xếp làm trên phần đã tải.
class Feed extends StatefulWidget {
  const Feed({
    super.key,
    required this.fetch,
    required this.itemBuilder,
    required this.searchText,
    required this.emptyText,
    this.emptyIcon = Icons.inbox_outlined,
    this.filters = const [],
    this.sorts = const [],
    this.pageSize = 30,
    this.hasMore,
    this.keyOf,
    this.header,
    this.footer,
    this.bulkBar,
    this.title,
  });

  final Future<List<Map<String, dynamic>>> Function(int take) fetch;
  final Widget Function(BuildContext context, Map<String, dynamic> item, FeedItemState state) itemBuilder;
  final String Function(Map<String, dynamic> item) searchText;
  final String emptyText;
  final IconData emptyIcon;
  final List<FeedFilter> filters;
  final List<FeedSort> sorts;
  final int pageSize;

  /// Mặc định: số dòng nhận được ≥ số đã xin.
  final bool Function(List<Map<String, dynamic>> items, int take)? hasMore;

  /// Khóa duy nhất của một dòng (bật chọn nhiều khi có [bulkBar]).
  final String Function(Map<String, dynamic> item)? keyOf;
  final List<Widget> Function(BuildContext context, Future<void> Function() reload)? header;
  final List<Widget> Function(BuildContext context)? footer;

  /// Thanh thao tác khi đang chọn: nhận các dòng đã chọn và hàm tải lại (gọi sau khi xong).
  final Widget Function(BuildContext context, List<Map<String, dynamic>> selected, Future<void> Function() done)?
      bulkBar;
  final String? title;

  @override
  State<Feed> createState() => FeedState();
}

class FeedState extends State<Feed> {
  List<Map<String, dynamic>> _items = [];
  bool _loading = true;
  String? _error;
  int _take = 0;
  String _query = '';
  int _filter = 0;
  int _sort = 0;
  final _selected = <String>{};

  @override
  void initState() {
    super.initState();
    _take = widget.pageSize;
    _load();
  }

  Future<void> _load() async {
    setState(() => _error = null);
    try {
      final items = await widget.fetch(_take);
      if (!mounted) return;
      setState(() {
        _items = items;
        _loading = false;
        // bỏ chọn những dòng không còn trong danh sách
        final keys = items.map(_key).toSet();
        _selected.removeWhere((k) => !keys.contains(k));
      });
    } catch (e) {
      if (mounted) {
        setState(() {
          _error = '$e';
          _loading = false;
        });
      }
    }
  }

  String _key(Map<String, dynamic> i) => widget.keyOf?.call(i) ?? '${i['id']}';

  Future<void> _loadMore() async {
    _take += widget.pageSize;
    await _load();
  }

  List<Map<String, dynamic>> get _visible {
    var list = _items.where((i) => widget.filters.isEmpty || widget.filters[_filter].test(i));
    final q = _query.trim().toLowerCase();
    if (q.isNotEmpty) list = list.where((i) => widget.searchText(i).toLowerCase().contains(q));
    final result = list.toList();
    if (widget.sorts.isNotEmpty) {
      // sắp xếp ổn định: các dòng bằng nhau giữ thứ tự máy chủ
      final order = {for (final (n, i) in _items.indexed) i: n};
      final compare = widget.sorts[_sort].compare;
      result.sort((a, b) {
        final c = compare(a, b);
        return c != 0 ? c : order[a]!.compareTo(order[b]!);
      });
    }
    return result;
  }

  bool get _hasMore =>
      widget.hasMore?.call(_items, _take) ?? _items.length >= _take;

  @override
  Widget build(BuildContext context) {
    if (_loading) return const Center(child: CircularProgressIndicator());
    if (_error != null) return ErrorState(message: _error!, retry: _load);

    final visible = _visible;
    final selecting = _selected.isNotEmpty;
    final chosen = _items.where((i) => _selected.contains(_key(i))).toList();
    final showTools = _items.length > 4 || _query.isNotEmpty || _filter != 0;

    return Column(children: [
      Expanded(
        child: RefreshIndicator(
          onRefresh: _load,
          child: ListView(
            physics: const AlwaysScrollableScrollPhysics(),
            padding: const EdgeInsets.fromLTRB(16, 12, 16, 24),
            children: [
              ...?widget.header?.call(context, _load),
              if (showTools) ...[
                TextField(
                  key: const Key('feedSearch'),
                  onChanged: (v) => setState(() => _query = v),
                  decoration: InputDecoration(
                      hintText: tr('Tìm theo số, tên, người lập…'), prefixIcon: const Icon(Icons.search), isDense: true),
                ),
                const SizedBox(height: 8),
                Row(children: [
                  if (widget.filters.length > 1)
                    Expanded(
                      child: SingleChildScrollView(
                        scrollDirection: Axis.horizontal,
                        child: Row(children: [
                          for (final (n, f) in widget.filters.indexed)
                            Padding(
                              padding: const EdgeInsets.only(right: 6),
                              child: ChoiceChip(
                                  key: Key('filter$n'),
                                  label: Text(f.label),
                                  selected: _filter == n,
                                  onSelected: (_) => setState(() => _filter = n)),
                            ),
                        ]),
                      ),
                    )
                  else
                    const Spacer(),
                  if (widget.sorts.length > 1)
                    PopupMenuButton<int>(
                      key: const Key('feedSort'),
                      tooltip: tr('Sắp xếp'),
                      icon: const Icon(Icons.sort),
                      onSelected: (v) => setState(() => _sort = v),
                      itemBuilder: (_) => [
                        for (final (n, s) in widget.sorts.indexed)
                          CheckedPopupMenuItem(value: n, checked: _sort == n, child: Text(s.label)),
                      ],
                    ),
                ]),
                const SizedBox(height: 4),
              ],
              if (visible.isEmpty)
                Empty(_items.isEmpty ? widget.emptyText : 'Không có kết quả khớp.', icon: widget.emptyIcon),
              for (final i in visible)
                widget.itemBuilder(
                  context,
                  i,
                  FeedItemState(
                    selecting: selecting,
                    selected: _selected.contains(_key(i)),
                    toggle: () => setState(() {
                      if (!_selected.remove(_key(i))) _selected.add(_key(i));
                    }),
                    reload: _load,
                  ),
                ),
              if (_hasMore)
                Padding(
                  padding: const EdgeInsets.only(top: 6),
                  child: OutlinedButton.icon(
                      key: const Key('loadMore'),
                      onPressed: _loadMore,
                      icon: const Icon(Icons.expand_more),
                      label: const Text('Tải thêm')),
                ),
              ...?widget.footer?.call(context),
            ],
          ),
        ),
      ),
      if (selecting && widget.bulkBar != null)
        Container(
          decoration: BoxDecoration(
              color: AppColors.surface, border: Border(top: BorderSide(color: AppColors.border))),
          child: SafeArea(
            top: false,
            child: Padding(
              padding: const EdgeInsets.fromLTRB(12, 8, 12, 8),
              child: Row(children: [
                IconButton(
                    key: const Key('clearSelection'),
                    tooltip: tr('Bỏ chọn'),
                    onPressed: () => setState(_selected.clear),
                    icon: const Icon(Icons.close)),
                Expanded(child: widget.bulkBar!(context, chosen, () async {
                  setState(_selected.clear);
                  await _load();
                })),
              ]),
            ),
          ),
        ),
    ]);
  }
}
