import 'dart:typed_data';

import 'package:image_picker/image_picker.dart';

/// Một ảnh chụp / chọn từ máy (đã được thu nhỏ khi lấy)
class PickedPhoto {
  const PickedPhoto(this.name, this.bytes);
  final String name;
  final Uint8List bytes;
}

enum PhotoOrigin { camera, gallery }

/// Lấy một ảnh; null nếu người dùng bỏ qua. Thay bằng bản giả khi kiểm thử.
typedef PhotoSource = Future<PickedPhoto?> Function(PhotoOrigin origin);

/// Ảnh tối đa 1600 px, chất lượng 80 để mỗi ảnh chỉ vài trăm KB (mạng di động, và máy chủ giới hạn 8 MB)
Future<PickedPhoto?> pickPhoto(PhotoOrigin origin) async {
  final f = await ImagePicker().pickImage(
      source: origin == PhotoOrigin.camera ? ImageSource.camera : ImageSource.gallery, maxWidth: 1600, maxHeight: 1600, imageQuality: 80);
  if (f == null) return null;
  return PickedPhoto(f.name, await f.readAsBytes());
}
