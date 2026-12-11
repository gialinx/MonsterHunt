# Monster Hunt

Game hành động góc nhìn thứ 3 lấy cảm hứng từ **Sekiro**: chiến đấu posture / parry / kết liễu, lén lút ám sát, và **co-op 1–4 người** vào phòng bằng mã.
Dự án cá nhân của **Vũ Quyền Gia Linh**, làm bằng **Unity 6 (URP)** từ 10/2026.

- ▶️ Video gameplay: https://youtu.be/iUaXApOrHWI
- 🎮 Bản chơi thử (Windows): *(sẽ cập nhật)*

> ⚠️ Repo này **chỉ chứa code, cài đặt project và tài liệu thiết kế**. Model, hoạt ảnh, hiệu ứng, âm thanh dùng asset bên thứ 3 (Asset Store, Mixamo...) nên không được phép đăng công khai. Vì vậy tải repo về sẽ **không mở chơi được** trong Unity, muốn chơi thì dùng bản build ở trên.

## Tính năng chính
- **Chiến đấu:** posture, đỡ / parry, né có thời gian bất tử, combo, kỹ năng tốn mana, cường hóa công / thủ, kết liễu khi vỡ posture.
- **Boss sói 2 giai đoạn:** chọn chuỗi đòn theo trọng số và khoảng cách, đòn không đỡ được có cảnh báo đỏ, giai đoạn 2 tru làm choáng và gọi quái hỗ trợ.
- **AI đánh hội đồng:** chỉ một số con được tấn công cùng lúc, số còn lại xếp vòng chờ lượt; quái hô đồng đội, đổi mục tiêu khi nhiều người chơi.
- **Lén lút:** thanh nghi ngờ, tầm nhìn / tiếng động, ám sát sau lưng và từ trên cao, đồng xu dụ quái, bom khói.
- **Co-op 1–4 người** (Netcode for GameObjects + Unity Relay): Host làm trọng tài cho AI và đồ vật, máy người bị đánh tự quyết đỡ / parry / né; gục ngã chờ cứu → thành ma bay về điểm hồi sinh; nghỉ ở tượng bằng bỏ phiếu; save tách **nhân vật** / **thế giới**.
- **2 nhân vật:** kiếm sĩ Paladin và pháp sư Maze (cầu lửa bay vòng cung không vẽ đường bay, sạc đổi mana lấy sức mạnh, mưa thiên thạch, pha lê băng).
- **Màn chơi dựng từ bản vẽ tay:** công cụ Editor đọc màu trong ảnh bản đồ (màu = độ cao) để dựng địa hình, nhà, quái, tượng, thang, vực.

## Cấu trúc code (`Assets/Scripts`)
| Thư mục | Nội dung |
|---|---|
| `Core/` | Đọc phím, quản lý game, save (nhiều ô save), mở / vào phòng, đồng bộ thế giới qua mạng |
| `Player/` | Di chuyển, camera, khóa mục tiêu, leo trèo, tương tác, nhân vật qua mạng (gục ngã / ma / phục hồi khi rớt mạng) |
| `Combat/` | Chiến đấu người chơi, AI quái (`TrainingDummy.*`), boss, phép thuật, posture / máu / mana, hitstop, tiếng động |
| `World/` | Tượng Phật (checkpoint), cửa, rương, thang, gờ, vực, phòng boss, trạng thái thế giới |
| `Items/` | Túi đồ, dùng / ném / thả item, đồ rơi |
| `UI/` | Menu chính, menu tạm dừng, thanh máu, cài đặt test |
| `Editor/` | Công cụ dựng màn chơi từ ảnh bản đồ, công cụ tạo item |

## Tài liệu thiết kế
- `BanDo/` – bản đồ Màn 1 vẽ tay (lưới 10m, màu = độ cao)
- `KyHieu_BanDo.md` – bảng ký hiệu vẽ bản đồ
- `ThietKe_NhiemVu.md` – nháp thiết kế nhiệm vụ co-op

## Ghi chú
- Code được viết với sự hỗ trợ của AI (Claude); thiết kế lối chơi, quyết định, test và chỉnh sửa do tôi thực hiện.
- Asset dùng trong game (không có trong repo): hoạt ảnh Mixamo, model Quaternius (CC0), quái Hatogame, hiệu ứng Hovl Studio và Real Spells Demo, Fantasy landscape (Pxltiger).
