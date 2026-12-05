namespace EProcurement.Web.Infrastructure;

/// <summary>Chương hướng dẫn xử lý sau nhận hàng: trả hàng cho NCC, hóa đơn ghi có, dung sai đối chiếu</summary>
public static partial class GuideContent
{
    private static GuideChapter Returns() => new("returns", "Trả hàng và hóa đơn ghi có", "truck",
        "Khi hàng nhận về lỗi, sai quy cách hoặc giao thừa: lập phiếu trả hàng, NCC xác nhận nhận lại, ghi nhận hóa đơn ghi có và để hệ thống tự trừ vào lần thanh toán kế tiếp.",
        new[]
        {
            new GuideSection("vendor-return", "Trả hàng cho nhà cung cấp", "Nhân viên mua hàng; Giám đốc, Kế toán xem",
                "Ghi nhận việc trả lại hàng đã nhận. Khi NCC xác nhận đã nhận lại, số lượng đã nhận đạt của PO giảm tương ứng để NCC giao bù hoặc để lập hóa đơn ghi có.",
                new[]
                {
                    "Mở chi tiết PO đã nhận hàng, bấm **Trả hàng** (hoặc **Giao nhận & thanh toán → Trả hàng cho NCC**).",
                    "Chọn **lý do**, phiếu nhận liên quan (nếu có) và nhập **số lượng trả** từng dòng. Hệ thống chỉ cho trả tối đa số đã nhận đạt trừ phần đang chờ trả. Bấm **Lập phiếu trả**.",
                    "Phiếu ở trạng thái **Nháp**. Bấm **Gửi trả hàng cho NCC** khi hàng đã giao đi.",
                    "Khi NCC nhận lại, nhập **chứng từ NCC xác nhận** (biên bản hoặc phiếu nhập lại) rồi bấm **Xác nhận**. Số đã nhận đạt của PO giảm; PO đã nhận đủ chuyển về **Nhận một phần** để NCC giao bù.",
                    "Nếu hóa đơn đã lập vượt số đã nhận sau khi trả, hệ thống nhắc đề nghị NCC xuất **hóa đơn ghi có** (xem mục sau).",
                },
                new[]
                {
                    "Phiếu **nháp hoặc đã gửi** có thể hủy (phải ghi lý do). Phiếu **đã được NCC xác nhận** không hủy được – điều chỉnh bằng nhận hàng mới.",
                    "Lý do **Khác** bắt buộc ghi rõ trong ghi chú.",
                    "Người có khai báo quan hệ lợi ích với NCC không xác nhận được phiếu trả của NCC đó.",
                },
                Array.Empty<GuideShot>(), "/VendorReturns", "Mở Trả hàng cho NCC") with
            {
                Statuses = new[]
                {
                    "Nháp|Mới lập, chưa gửi|Gửi trả hàng cho NCC hoặc hủy",
                    "Đã gửi trả NCC|Hàng đã chuyển đi, chờ NCC xác nhận|Nhập chứng từ xác nhận khi NCC nhận lại",
                    "NCC đã nhận lại|Số đã nhận của PO đã giảm|Ghi nhận hóa đơn ghi có nếu cần",
                    "Đã hủy|Hủy khi chưa được NCC xác nhận|—",
                },
                Rules = new[]
                {
                    "Số trả mỗi dòng ≤ số đã nhận đạt − số đang chờ trả ở các phiếu khác.",
                    "Ngày trả không ở tương lai; phiếu nhận liên quan phải thuộc cùng PO.",
                    "Xác nhận phiếu giảm số đã nhận nhưng không xóa phiếu nhận hàng gốc – lịch sử nhận hàng vẫn đầy đủ.",
                },
                Example = new[]
                {
                    "Nạp **Dữ liệu mẫu**, đăng nhập `buyer`, mở một PO đã nhận hàng và bấm **Trả hàng**.",
                    "Nhập số lượng trả, lập phiếu, gửi rồi xác nhận; quay lại PO để thấy số đã nhận giảm.",
                },
                Trouble = new[]
                {
                    "Không thấy nút Trả hàng|PO chưa nhận hàng, đã hủy, hoặc bạn không thuộc bộ phận mua hàng.",
                    "Báo vượt số còn trả được|Đang có phiếu trả khác (nháp / đã gửi) giữ phần số lượng – xử lý hoặc hủy phiếu đó trước.",
                }
            },
            new GuideSection("credit-note", "Hóa đơn ghi có và dung sai đối chiếu", "Kế toán; Giám đốc xem",
                "Ghi nhận hóa đơn điều chỉnh giảm của NCC (trả hàng, điều chỉnh giá, chiết khấu). Sau khi xác nhận, số tiền tự động trừ vào đề nghị thanh toán hóa đơn kế tiếp của NCC.",
                new[]
                {
                    "Từ phiếu trả hàng đã xác nhận bấm **Ghi nhận hóa đơn ghi có** (số tiền tự điền theo giá trị trả), hoặc mở **Hóa đơn ghi có → Ghi nhận** cho các trường hợp điều chỉnh giá / chiết khấu.",
                    "Nhập **số hóa đơn điều chỉnh của NCC**, ngày, tiền hàng giảm, thuế GTGT giảm; chọn hóa đơn gốc nếu có. Bấm **Ghi nhận** – chứng từ ở trạng thái **Chờ xác nhận**.",
                    "Một **kế toán khác** người ghi nhận mở chứng từ và bấm **Xác nhận** (hoặc **Từ chối** kèm lý do).",
                    "Khi lập **đề nghị thanh toán** theo hóa đơn kế tiếp của NCC, hệ thống tự **trừ ghi có** (dòng \"Trừ hóa đơn ghi có của NCC\"). Nếu đề nghị bị từ chối, ghi có được hoàn lại để trừ lần sau.",
                },
                new[]
                {
                    "Mỗi chứng từ ghi có được trừ **nguyên số tiền**, tổng không vượt số phải trả của đề nghị; chứng từ lớn hơn số phải trả chờ đề nghị lớn hơn.",
                    "Tổng ghi có không vượt giá trị hóa đơn gốc (hoặc giá trị PO nếu không chọn hóa đơn); số hóa đơn điều chỉnh của NCC không được ghi hai lần.",
                    "**Dung sai đối chiếu 3 bên:** đặt `Procurement:MatchQtyTolerancePercent` và `Procurement:MatchPriceTolerancePercent` (mặc định 0). Hóa đơn lệch trong dung sai được coi là khớp; vượt dung sai thì **Lệch – chờ xử lý** và Giám đốc quyết định chấp nhận hay từ chối như trước.",
                },
                Array.Empty<GuideShot>(), "/CreditNotes", "Mở Hóa đơn ghi có") with
            {
                Statuses = new[]
                {
                    "Chờ xác nhận|Mới ghi nhận|Kế toán khác xác nhận hoặc từ chối",
                    "Đã xác nhận – chờ trừ vào thanh toán|Sẵn sàng trừ|Tự trừ vào đề nghị thanh toán kế tiếp của NCC",
                    "Đã trừ vào thanh toán|Đã gắn với một đề nghị thanh toán|Hoàn lại nếu đề nghị đó bị từ chối",
                    "Từ chối|Không hợp lệ|—",
                },
                Rules = new[]
                {
                    "Người ghi nhận không được tự xác nhận (Quản trị được ngoại lệ).",
                    "Tiền hàng giảm > 0; tổng giảm trừ = tiền hàng + thuế GTGT.",
                    "Người có khai báo quan hệ lợi ích với NCC không xác nhận được ghi có của NCC đó.",
                },
                Example = new[]
                {
                    "Sau khi xác nhận một phiếu trả hàng, đăng nhập `ketoan.tt` ghi nhận hóa đơn ghi có, rồi đăng nhập kế toán khác xác nhận.",
                    "Lập đề nghị thanh toán một hóa đơn khác của cùng NCC: thấy dòng trừ ghi có trong đề xuất và trong đề nghị thanh toán.",
                },
                Trouble = new[]
                {
                    "Báo vượt giá trị chứng từ gốc|Đã có ghi có khác cho cùng hóa đơn / PO – kiểm tra danh sách, hoặc chọn đúng hóa đơn gốc.",
                    "Ghi có không được trừ vào thanh toán|Chứng từ chưa xác nhận, hoặc lớn hơn số phải trả của đề nghị đó – chờ đề nghị lớn hơn.",
                }
            },
        });
}
