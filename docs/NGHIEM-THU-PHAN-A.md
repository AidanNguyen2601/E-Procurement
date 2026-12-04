# Nghiệm thu "Làm cứng vận hành" – kịch bản cho người dùng thật

Thực hiện trên môi trường thử, ghi kết quả (Đạt / Không đạt / Ghi chú) và người thực hiện. Phần tự động (test, quét) đã chạy; các mục dưới đây cần **con người** vì phụ thuộc thiết bị, hạ tầng và thói quen làm việc.

## A. Ghi đồng thời
| # | Việc làm | Kỳ vọng |
|---|---|---|
| A1 | Hai người dùng cùng mở sửa một đề nghị mua hàng / hàng hóa / NCC; người 1 lưu, người 2 lưu sau | Người 2 thấy thông báo "vừa được người khác cập nhật", form tải lại dữ liệu của người 1, không mất dữ liệu người 1 |
| A2 | Giám đốc bấm Duyệt hai lần liên tiếp (nhấp đúp) trên một chứng từ | Chỉ một lần có hiệu lực, không lỗi trắng trang |

## B. Xác thực hai lớp
| # | Việc làm | Kỳ vọng |
|---|---|---|
| B1 | Bật 2FA bằng **điện thoại thật** (Google / Microsoft Authenticator): quét QR, nhập mã | Bật được; hiện 10 mã khôi phục |
| B2 | Đăng xuất, đăng nhập: mật khẩu rồi mã | Vào được; mã sai bị từ chối; 5 lần sai bị khóa 15 phút |
| B3 | Đăng nhập bằng mã khôi phục; thử dùng lại mã đó | Lần đầu vào được; lần hai bị từ chối |
| B4 | Quản trị bắt buộc 2FA cho vai trò Kế toán; Kế toán chưa bật đăng nhập | Bị chuyển thẳng tới trang bật 2FA, chưa vào được chức năng khác |
| B5 | Quản trị đặt lại 2FA cho một người dùng | Người đó đăng nhập chỉ cần mật khẩu và phải bật lại nếu bị bắt buộc |
| B6 | Điện thoại lệch giờ > 1 phút | Ghi nhận hiện tượng (mã báo sai) để hướng dẫn người dùng bật đồng bộ giờ tự động |

## C. Sao lưu và phục hồi
| # | Việc làm | Kỳ vọng |
|---|---|---|
| C1 | *Sao lưu ngay*, rồi *Diễn tập* trên bản vừa tạo | "Diễn tập phục hồi thành công; 13 bảng chính khớp" |
| C2 | Chạy `scripts\backup.ps1 -Dest <ổ khác>` | Có tệp .bak và .sha256 ở đích; kiểm tra băm khớp |
| C3 | **Trên máy thử (không phải sản xuất):** `restore.ps1 -File <bak> -Live -Force`, sau đó đăng nhập, kiểm tra vài chứng từ | Dữ liệu đúng thời điểm sao lưu; ứng dụng khởi động bình thường |
| C4 | Tắt SQL Server vài phút rồi bật lại; theo dõi `/health/ready` | `Unhealthy` khi mất kết nối, về `Healthy` khi có lại; web tự kết nối lại |
| C5 | Sau 1 ngày chạy: xem trang *Sao lưu & phục hồi* | Có bản "Định kỳ" mới; Chủ nhật có kết quả diễn tập |

## D. Nâng cấp phiên bản
| # | Việc làm | Kỳ vọng |
|---|---|---|
| D1 | Triển khai bản mới lên **bản sao** CSDL sản xuất (phục hồi từ sao lưu) | Log có "Đã sao lưu trước khi nâng cấp", migration được áp, dữ liệu nguyên vẹn, người dùng đăng nhập được |
| D2 | Đối chiếu số liệu: số đề nghị, hợp đồng, thanh toán trước và sau nâng cấp | Khớp |

## E. Nhật ký thay đổi
| # | Việc làm | Kỳ vọng |
|---|---|---|
| E1 | Sửa giá hàng hóa, đổi vai trò người dùng, đổi cấu hình; mở *Nhật ký thay đổi dữ liệu* | Có dòng cho từng trường: ai, lúc nào, cũ → mới; không lộ mật khẩu / khóa 2FA |
| E2 | Người không phải Quản trị / Giám đốc mở trang nhật ký | Bị từ chối |

## F. SSO (chỉ khi tổ chức dùng)
| # | Việc làm | Kỳ vọng |
|---|---|---|
| F1 | Đăng ký ứng dụng ở nhà cung cấp danh tính, điền mục `Sso` | Nút SSO xuất hiện ở trang đăng nhập |
| F2 | Đăng nhập SSO bằng tài khoản có email trùng người dùng trong hệ thống | Vào đúng người, đúng vai trò |
| F3 | Đăng nhập SSO bằng email chưa có tài khoản | Bị từ chối kèm thông báo rõ ràng |
| F4 | `AllowLocalLogin=false`: thử đăng nhập mật khẩu bằng người dùng thường / Quản trị | Người thường bị từ chối; Quản trị vào được qua `?local=1` |

## G. Hiệu năng và tải (cần dữ liệu và người dùng thật)
| # | Việc làm | Kỳ vọng |
|---|---|---|
| G1 | 20–50 người dùng đồng thời thao tác trong giờ cao điểm (hoặc công cụ tải như k6 / JMeter trên bản sao dữ liệu thật) | Thời gian phản hồi < 3 giây cho 95% yêu cầu; không có 5xx; không có cảnh báo "yêu cầu chậm" kéo dài |

Ký xác nhận: ____________________  Ngày: ____________
