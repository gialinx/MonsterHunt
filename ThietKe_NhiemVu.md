# Thiết kế nhiệm vụ & co-op

File ghi ý tưởng thiết kế nhiệm vụ cho chế độ nhiều người (1–4 người). Viết thêm vào bất cứ lúc nào.
Phần nào đã chốt thì ghi **(đã chốt)**, còn đang nghĩ thì để **(nháp)**.

---

## 1. Ý tưởng gốc (nháp)

1. **Nhiệm vụ có giới hạn thời gian**: càng nhiều người thì thời gian càng ngắn.
2. **Càng nhiều người thì càng nhiều việc phải làm.**
3. **Nhiệm vụ phải làm cùng lúc**: truyền năng lượng cùng lúc, ám sát thật nhanh nhiều mục tiêu ở xa nhau.
4. **Kỹ năng cần đồng đội hỗ trợ**: buff diện rộng, hiệu ứng khi đứng gần đồng đội, truyền năng lượng sạc cho đồng đội để phá giới hạn năng lượng, dùng kỹ năng đặc biệt.
5. **Chia vai**: một người thu hút sự chú ý, một người lẻn đi tìm kiếm / làm nhiệm vụ cùng lúc.

---

## 2. Nguyên tắc cân bằng (nháp, đề xuất)

1. **Cân bằng bằng SỐ VIỆC, không bằng máu quái.** Đông người thì có nhiều mục tiêu / cần gạt / điểm phải giữ hơn, ở những nơi xa nhau, nên người chơi phải tách ra. Mỗi người vẫn gần như đấu tay đôi với quái, giữ được cảm giác Sekiro. Máu / posture quái chỉ tăng nhẹ theo số người (nếu cần).
2. **Nhiệm vụ nào cũng chơi được một mình**, trừ khi ghi rõ "chỉ co-op" (chỉ dùng cho nhiệm vụ phụ). Nhiệm vụ "làm cùng lúc" phải có cách cho 1 người: thời gian chờ dài hơn, vật phẩm giữ trạng thái, cơ quan hẹn giờ...
3. **Không bắt chờ người chậm nhất.** Ai xong phần mình thì có việc khác: đi hỗ trợ, dọn quái, tìm rương, mở đường tắt.
4. **Thời gian giữ nguyên, số việc tăng** dễ hiểu và công bằng hơn "thời gian giảm theo số người". Chỉ dùng "thời gian giảm" khi các việc làm song song được.
5. **Đi chung hay tách ra** là lựa chọn của người chơi: đi chung thì mạnh hơn (buff, hồi cho nhau), tách ra thì làm việc nhanh hơn. Nhiệm vụ hay là nhiệm vụ buộc người chơi đổi giữa hai kiểu này.

---

## 3. Khuôn mẫu một nhiệm vụ

Chép khuôn này khi viết nhiệm vụ mới:

```
## Nhiệm vụ: <tên>
- Loại: chính / phụ / chỉ co-op
- Khu vực: <ở đâu trong bản đồ>
- Mục tiêu: <người chơi phải làm gì, 1 câu>
- Theo số người:   1 người: ... | 2 người: ... | 3 người: ... | 4 người: ...
- Thời gian: <không có / bao nhiêu giây, tính từ lúc nào>
- Thất bại khi: <điều gì xảy ra thì thua, thua rồi thì sao>
- Gợi ý vai trò: <ai nên làm gì>
- Cách chơi 1 người: <khác gì so với co-op>
- Phần thưởng: <item / KeyItem / mở đường tắt...>
- Cần làm thêm trong game: <hệ thống / animation / object mới cần có>
```

---

## 4. Nhiệm vụ mẫu (nháp)

### Nhiệm vụ: Đêm không trăng
- Loại: chính
- Khu vực: doanh trại phía bắc đền
- Mục tiêu: ám sát các thủ lĩnh trước khi họ kịp báo động cho nhau.
- Theo số người: 1 người: 2 thủ lĩnh | 2 người: 3 | 3 người: 4 | 4 người: 5 (đứng xa nhau, mỗi con có 1–2 lính gác)
- Thời gian: giết hết trong **10 giây** kể từ khi con đầu tiên chết (1 người: **40 giây**)
- Thất bại khi: còn thủ lĩnh sống khi hết giờ: nó thổi tù và, cả khu báo động, các thủ lĩnh còn lại chạy về một chỗ đánh hội đồng (vẫn thắng được nhưng khó hơn nhiều).
- Gợi ý vai trò: một người dùng đồng xu dụ lính gác tách khỏi thủ lĩnh; những người khác nấp sẵn trên mái / sau lưng mục tiêu, đếm ngược rồi cùng ra tay.
- Cách chơi 1 người: ít mục tiêu hơn, thời gian dài hơn; dùng bom khói để chạy giữa hai mục tiêu.
- Phần thưởng: Chìa khóa kho vũ khí (KeyItem, cả phòng cùng nhận).
- Cần làm thêm trong game: đồng hồ nhiệm vụ trên HUD, quái "thủ lĩnh" biết báo động toàn khu, quái chạy tập hợp.

### Nhiệm vụ: Mạch năng lượng
- Loại: chính
- Khu vực: sân tháp chuông
- Mục tiêu: truyền năng lượng vào các cột đá cùng lúc để mở cổng tháp.
- Theo số người: 1 người: 2 cột | 2 người: 2 cột | 3 người: 3 cột | 4 người: 4 cột
- Thời gian: mỗi cột phải được giữ (đứng truyền) **liên tục 8 giây**; tất cả các cột phải sáng cùng một lúc.
- Thất bại khi: không thua hẳn. Đang truyền mà bị đánh trúng thì cột đó tắt dần, phải truyền lại. Quái kéo tới liên tục trong lúc truyền.
- Gợi ý vai trò: người truyền đứng yên (không đánh được), người còn lại bảo vệ; đông người thì mỗi người một cột, vừa truyền vừa đỡ đòn cho nhau.
- Cách chơi 1 người: cột đã sáng giữ được **20 giây** (thay vì tắt ngay) nên kịp chạy sang cột kia.
- Phần thưởng: mở cổng tháp + đường tắt về tượng Phật.
- Cần làm thêm trong game: object "cột năng lượng" (tương tác giữ nút), hiệu ứng sáng, quái xuất hiện theo đợt.

### Nhiệm vụ: Kẻ dụ, người lẻn
- Loại: phụ
- Khu vực: nhà kho có nhiều lính gác
- Mục tiêu: lấy cuốn sổ trong rương ở giữa kho mà **không để rương bị phát hiện mở** (lính thấy rương mở thì khóa cửa kho, phải tìm đường khác).
- Theo số người: 1 người: 3 lính gác | 2 người: 5 | 3 người: 6 | 4 người: 8 (thêm lính tuần tra quanh kho)
- Thời gian: không có.
- Thất bại khi: lính thấy người lẻn tới gần rương: báo động, rương bị khóa, phải chờ nghỉ tượng Phật mới thử lại.
- Gợi ý vai trò: một người cố tình để lộ, chạy vòng ngoài kéo lính đi (lính đuổi người gây chú ý); người còn lại lẻn qua mái vào kho.
- Cách chơi 1 người: dùng đồng xu / bom khói thay cho người dụ.
- Phần thưởng: Cuộn thư cũ (manh mối cho nhiệm vụ khác).
- Cần làm thêm trong game: quái biết nhiều người chơi + chọn người để đuổi (Bước 0 co-op), rương "bị phát hiện" khi quái nhìn thấy.

---

## 5. Kỹ năng hỗ trợ đồng đội (nháp)

| Kỹ năng | Tác dụng khi chơi chung | Khi chơi 1 người |
|---|---|---|
| Hô xung trận (buff diện rộng) | Mọi người trong 8m tăng sát thương posture vài giây | Chỉ buff bản thân, yếu hơn |
| Kề vai (bị động) | Đứng gần đồng đội ≤ 5m: posture hồi nhanh hơn | Không có, bù bằng kỹ năng bị động khác |
| Truyền năng lượng | Sạc cho đồng đội vượt giới hạn năng lượng, mở kỹ năng đặc biệt | Tự sạc chậm bằng cách parry |
| Đỡ dậy nhanh | Đỡ đồng đội ngã nhanh gấp đôi | Không dùng |

---

## 6. Câu hỏi còn mở

- **Năng lượng** là thanh mới (bên cạnh máu / posture)? Nạp bằng cách nào: parry, ám sát, đánh trúng?
- Kỹ năng chọn tự do hay theo "lớp nhân vật" (người dụ, sát thủ, hỗ trợ)?
- Nhiệm vụ nhận từ đâu: NPC, bảng thông báo, tự kích hoạt khi tới khu vực?
- Thua nhiệm vụ thì phạt gì: làm lại ngay, hay phải nghỉ tượng Phật?
- Người vào phòng giữa chừng khi nhiệm vụ đang chạy: số việc có tăng thêm không?

---

## 7. Đưa vào game (làm sau)

Biến khuôn mẫu ở mục 3 thành dữ liệu, giống cách item dùng `ItemData`:
- **Hệ thống nhiệm vụ chung**: mục tiêu, đồng hồ, điều kiện thua, số việc theo số người.
- **Mỗi nhiệm vụ là một asset** (ScriptableObject) điền số.
- **Đặt trong scene** các điểm: cần gạt, cột năng lượng, mục tiêu ám sát, rương nhiệm vụ.
- Trước khi làm cả hệ thống: **làm thử 1 nhiệm vụ nhỏ** (đề xuất "Kẻ dụ, người lẻn") để kiểm tra có vui không.
