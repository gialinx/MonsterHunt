# Bảng ký hiệu vẽ bản đồ màn chơi (Sekiro2)

Bảng dùng khi người dùng vẽ sơ đồ màn chơi rồi gửi Claude để dựng thành màn thật (như `Editor/Man1Builder.cs`).
Thống nhất ngày 10/12/2026. Muốn thêm hay đổi ký hiệu thì sửa thẳng file này.

**Nguyên tắc chung**
- Mỗi ký hiệu có **hình + chữ**. Vẽ có màu thì thêm màu cho dễ nhìn; vẽ bút chì đen trắng thì chỉ cần **chữ**.
- Chữ viết **HOA**, đặt trong hoặc ngay cạnh hình.
- Thứ cần ghép đôi (chìa ↔ cửa, công tắc ↔ cửa...) thì **đánh số giống nhau**: `K1` mở `C1`.
- Thứ gì không có trong bảng: vẽ tùy ý rồi **ghi chú bằng chữ** cạnh nó. Claude sẽ hỏi lại nếu không hiểu.
- Cột "Game có chưa": **Có** = dựng ngay được. **Chưa** = phải viết code thêm (vẫn cứ vẽ, Claude báo trước khi làm).

---

## 1. Khung bản đồ (bắt buộc)

| Vẽ gì | Cách vẽ | Ghi chú |
|---|---|---|
| **Thước đo** | Vẽ trên lưới ô vuông, ghi ở góc: `1 ô = 10m` | Khuyên dùng 1 ô = 5m (khu chi tiết) hoặc 10m (toàn màn). Không có thước thì Claude phải đoán. |
| **Hướng Bắc** | Mũi tên ghi `B` | Không bắt buộc. Mặc định: phía trên ảnh = hướng đi tới boss (+Z trong Unity). |
| **Điểm xuất phát** | Hình tam giác ▲ ghi `XP`, mũi tên chỉ hướng nhìn | Chỗ người chơi xuất hiện khi New Game. |
| **Hướng đi chính** | Mũi tên to, nét đứt, ghi `→ BOSS` | Đường người chơi nên đi. |
| **Tên khu** | Chữ to trong khung: `[1] LÀNG HOANG` | Đánh số khu theo thứ tự chơi. |
| **Ảnh phóng to** | Khoanh vùng nét đứt, ghi `XEM ẢNH 2` | Khu nhiều chi tiết thì vẽ riêng 1 ảnh to hơn. |

## 2. Độ cao và địa hình

Ảnh nhìn từ trên xuống không thấy cao thấp, nên **phải ghi số**.

| Vẽ gì | Cách vẽ | Game có chưa |
|---|---|---|
| **Độ cao một vùng** | Ghi số trong tam giác: `△12` = cao 12m so với chỗ xuất phát. Số âm = thấp hơn: `△-5` | Có |
| **Tô màu theo độ cao** (nếu vẽ màu) | Xanh lá đậm = thấp → vàng → nâu → trắng = cao. Ghi bảng màu ở góc | Có |
| **Dốc thoai thoải** (đi bộ lên được) | Mũi tên nhỏ chỉ chiều đi LÊN, ghi `DỐC` | Có |
| **Vách đứng** (không đi được, phải leo) | Đường kẻ đậm có răng cưa `╫╫╫` về phía thấp, ghi độ cao 2 bên: `△0 ╫╫ △12` | Có |
| **Vực / hố rơi** | Tô đen hoặc gạch chéo dày `▓`, ghi `VỰC` + độ rộng: `VỰC 2m` | Có (rơi mất máu, về mép) |
| **Chỗ nhảy qua** | Mũi tên cong ⤻ qua vực, ghi `NHẢY` | Có (vực ≤ 2m nhảy được) |
| **Núi / tường đá bao quanh** (biên màn) | Tô xám đậm hoặc đường răng cưa dày | Có |
| **Đồi nhỏ, gò đất** | Vòng tròn chồng nhau (đường đồng mức), ghi `△` ở đỉnh | Có |
| **Mặt phẳng bằng** (sân, nền nhà) | Khung chữ nhật mảnh, ghi `BẰNG` | Có |
| **Nước nông** (lội được) | Tô xanh nhạt, sóng `~~~`, ghi `NƯỚC NÔNG` | Chưa (chỉ hiện hình, chưa chậm / tiếng lội) |
| **Nước sâu / sông / hồ** | Tô xanh đậm `≈≈≈`, ghi `NƯỚC SÂU` | Chưa (cần bơi hoặc coi như vực) |
| **Hang / đường hầm** | Đường nét đứt có mái vòm ∩, ghi `HANG` | Chưa (Terrain không khoét hang; dựng bằng đá / tường) |

## 3. Đường đi

| Vẽ gì | Cách vẽ | Game có chưa |
|---|---|---|
| **Đường mòn / đường đất** | 2 nét song song, ghi bề rộng: `ĐƯỜNG 3m` | Có |
| **Đường lát đá** | 2 nét song song có ô gạch bên trong | Có |
| **Lối hẹp** (khe, gờ đi bộ) | 1 nét đậm, ghi `HẸP 1.5m` | Có |
| **Cầu** | 2 nét song song bắc qua vực / sông, ghi `CẦU` | Chưa (dựng được bằng mảnh gói, chưa có cầu gãy / cầu treo) |
| **Cầu thang bộ** | Bậc thang ≡ có mũi tên chỉ chiều lên | Có (dựng bằng mảnh / dốc) |
| **Đường tắt mở từ phía sau** (kiểu Souls) | Nét đứt ghi `TẮT`, ghi phía nào mở được | Chưa (cần cửa chỉ mở từ 1 phía) |
| **Đường bí mật** | Nét chấm `· · ·`, ghi `BÍ MẬT` | Chưa (tường giả) |

## 4. Leo trèo

| Vẽ gì | Cách vẽ | Game có chưa |
|---|---|---|
| **Thang** | Hình thang `H` (2 thanh + bậc), ghi chiều cao: `H 6m`, mũi tên chỉ phía người leo quay mặt vào | Có |
| **Gờ bám** (nhảy tới tự bám, có vạch vàng) | Đoạn kẻ vàng `━━` sát vách, ghi `GỜ` + độ cao: `GỜ △4` | Có |
| **Chuỗi leo** (gờ → thang → gờ...) | Đánh số thứ tự: `GỜ1 → GỜ2 → H3` | Có |
| **Mái nhà leo lên được** | Viền mái gạch chéo, ghi `MÁI ĐI ĐƯỢC` | Có (quái không lên được mái) |
| **Dây leo / tường leo tự do** | Đường lượn sóng dọc vách, ghi `DÂY LEO` | Chưa |
| **Móc câu (grappling)** | Hình mỏ neo ⚓, ghi `MÓC` | Chưa |

## 5. Công trình

Nhà / đền / tháp ghép từ gói **Medieval Village MegaKit** (tường gạch, mái ngói, cột) và **Fantasy landscape** (nhà nguyên khối, quán rượu, cối xay, tường thành, hàng rào gỗ).

| Vẽ gì | Cách vẽ | Game có chưa |
|---|---|---|
| **Nhà** | Hình chữ nhật đặc, ghi `N` + số tầng: `N2` = 2 tầng. Vạch ngắn ở cạnh = phía cửa | Có |
| **Nhà vào bên trong được** | Hình chữ nhật rỗng (chỉ viền), ghi `N-VÀO` | Có (dựng tường + chừa cửa) |
| **Nhà đổ nát** | Hình chữ nhật viền đứt, ghi `N-ĐỔ` | Có |
| **Tháp** | Hình tròn hoặc vuông nhỏ đặc, ghi `THÁP` + chiều cao: `THÁP 9m` | Có |
| **Đền / điện** | Hình chữ nhật viền đôi, ghi `ĐỀN` | Có |
| **Tường / tường thành** | Đường kẻ đậm, ghi cao: `TƯỜNG 3m` | Có |
| **Hàng rào gỗ** (thấp, chắn đường) | Đường răng lược `┴┴┴` | Có |
| **Cổng (không khóa)** | Khoảng hở trong tường, 2 chấm 2 bên `• •` | Có |
| **Cột trụ** | Chấm tròn nhỏ đặc `•`, ghi `CỘT` nếu dễ nhầm | Có |
| **Cối xay gió** | Dấu `✕` trong vòng tròn, ghi `CỐI XAY` | Có |
| **Miếu / bàn thờ nhỏ** | Hình vuông nhỏ có mái `⌂` | Có |
| **Lều, trại** | Tam giác nhỏ `Δ`, ghi `TRẠI` | Có (dựng tạm từ mảnh gói) |

## 6. Cửa, chìa, rương, điểm lưu

| Vẽ gì | Cách vẽ | Game có chưa |
|---|---|---|
| **Tượng Phật (điểm lưu / nghỉ)** | Ngôi sao ★, ghi `TP` + tên: `TP Đỉnh vách` | Có |
| **Cửa khóa** | Đoạn kẻ đậm chắn lối + ổ khóa 🔒, ghi `C1`, `C2`... | Có |
| **Chìa khóa** | Hình chìa 🔑 hoặc chữ `K1` (mở cửa `C1`) | Có |
| **Cổng to khóa** (cổng đền, cổng thành) | Như cửa khóa, ghi `CỔNG C3` | Có |
| **Cửa không khóa** (mở / đóng tự do) | Đoạn kẻ mảnh + cung tròn chỉ hướng mở | Có |
| **Cửa mở bằng công tắc / cần gạt** | Cửa ghi `CG1`, cần gạt ghi `G1` | Chưa |
| **Rương** | Hình vuông có nắp `⊟`, ghi `R` + đồ bên trong nếu muốn: `R (bình máu ×2)`. Để trống = ngẫu nhiên | Có |
| **Rương có khóa** | `⊟🔒` ghi `R-K2` (cần chìa `K2`) | Chưa |

## 7. Đồ nhặt dưới đất

Ghi chữ trong vòng tròn nhỏ ○. Số lượng ghi sau dấu ×.

| Chữ | Đồ | Game có chưa |
|---|---|---|
| `BM` | Bình máu (nạp lại ở tượng Phật) | Có |
| `BL` | Bình linh lực (hồi mana) | Có |
| `TH` | Thuốc posture (PostureTonic) | Có |
| `XU` | Đồng xu (ném dụ quái) | Có |
| `KH` | Bom khói | Có |
| `?` | Đồ ngẫu nhiên | Có |
| `ĐỒ: tên` | Đồ mới chưa có, ghi tên + công dụng | Chưa (tạo item mới) |

## 8. Quái

Vẽ **chấm tròn đặc** (màu đỏ nếu có màu), chữ bên trong = loại quái.
**Gạch ngắn từ chấm = hướng quái đang nhìn** (quan trọng cho lén lút: quay lưng thì ám sát được).

| Chữ | Quái | Game có chưa |
|---|---|---|
| `RA` | Rake (quái thường) | Có |
| `MA` | Maria | Có |
| `CA` | Catfish | Có |
| `WA` | Watcher (mắt bay) | Có (hiện chỉ dùng làm quái boss gọi ra, đặt riêng được) |
| `BO` | Minotaur (người đầu bò cầm rìu) | Chưa (asset có sẵn, chưa làm quái) |
| `Q` | Quái bất kỳ (Claude tự chọn loại) | Có |
| `Q?:tên` | Quái mới, ghi mô tả | Chưa |

Ghi thêm cạnh chấm:

| Ký hiệu | Nghĩa | Game có chưa |
|---|---|---|
| `×3` | Nhóm 3 con đứng gần nhau: `RA×3` | Có |
| Nét đứt có mũi tên `- - →` nối các điểm | **Đường đi tuần** của con đó | Có (đi tuần qua các điểm) |
| `Zz` | Quái ngồi / ngủ, chưa cảnh giác | Chưa (có trạng thái đứng yên, chưa có động tác ngủ) |
| `!` | Quái gác, nhìn xa hơn | Có (chỉnh tầm nhìn) |
| `CAO` | Quái đứng trên cao (tường, tháp) | Có (cần NavMesh trên đó) |
| `TRỐN` | Quái nấp, phục kích khi người chơi tới | Chưa |
| `CUNG` | Quái bắn xa | Chưa (chưa có quái tầm xa) |

## 9. Boss

| Vẽ gì | Cách vẽ | Game có chưa |
|---|---|---|
| **Boss** | Ngôi sao 5 cánh tô đặc hoặc chấm to có vương miện, ghi tên: `BOSS SÓI` | Có (sói 2 giai đoạn) |
| **Boss mới** | Như trên, ghi `BOSS: mô tả` | Chưa |
| **Vùng phòng boss** (vào là boss phát hiện ngay) | Khoanh vùng nét đứt đậm, ghi `PHÒNG BOSS` | Có |
| **Cửa sương / cửa khóa khi đánh boss** | Kẻ đôi `‖` ở lối vào, ghi `KHÓA KHI ĐÁNH` | Chưa |
| **Tượng Phật trước boss** | ★ như mục 6 (nên có, đỡ đi xa khi chết) | Có |

## 10. Lén lút và môi trường

| Vẽ gì | Cách vẽ | Game có chưa |
|---|---|---|
| **Cỏ cao / bụi rậm để nấp** | Chữ `w w w` tô xanh, ghi `NẤP` | Chưa (ngồi giảm tầm nhìn quái, chưa có bụi che hẳn) |
| **Chỗ ám sát từ trên cao** | Mũi tên chỉ xuống ↓ từ mái / gờ tới quái, ghi `ÁM SÁT` | Có |
| **Cây (trang trí)** | Vòng tròn có chấm giữa ⊙. Nhiều cây = vẽ cụm, ghi `RỪNG` | Có (cây gói Fantasy landscape) |
| **Đá tảng** | Hình đa giác góc cạnh, ghi `ĐÁ` | Có |
| **Thùng, xe kéo, bao tải** (vật chắn, nấp sau được) | Hình vuông nhỏ gạch chéo `⊠` | Có |
| **Đuốc / đèn** | Chấm vàng có tia `✲`, ghi `ĐÈN` | Có (đèn Unity) |
| **Lửa trại** | `✲` trong vòng tròn, ghi `LỬA` | Có (hiệu ứng có sẵn) |
| **Sương mù** | Vùng tô xám mờ, ghi `SƯƠNG` | Có |
| **Bẫy** (gai, đá lăn...) | Dấu `X` đỏ, ghi loại: `BẪY GAI` | Chưa |
| **Âm thanh môi trường** (thác nước, gió...) | Nốt nhạc ♪ + tên | Chưa (cần file âm thanh) |

## 11. Ý đồ thiết kế (ghi chữ, không cần hình)

Ghi cạnh vùng liên quan, đầu dòng bằng `→`:
- `→ BẮT BUỘC LEO`, `→ BẮT BUỘC LÉN`, `→ NÊN ÁM SÁT TỪ SAU`
- `→ KHÓ` / `→ DỄ`, `→ NGHỈ NGƠI` (khu yên tĩnh, không quái)
- `→ CẢNH ĐẸP` (đứng đây nhìn ra xa thấy đền...)
- `→ THỜI GIAN ~3 PHÚT` (ước lượng đoạn này chơi bao lâu)
- `→ CO-OP` (đoạn cần 2 người, ví dụ 1 người kéo cần, 1 người qua cửa: chưa có)

---

## Trước khi gửi ảnh, kiểm tra nhanh
1. Có **thước đo** (`1 ô = ...m`) chưa?
2. Có **điểm xuất phát** `XP` và **boss** chưa?
3. Mọi vùng cao thấp khác nhau đã ghi **`△số`** chưa?
4. Mỗi **cửa khóa** `C1` có **chìa** `K1` tương ứng chưa? Chìa có lấy được trước khi tới cửa không?
5. Có ít nhất 1 **tượng Phật** ★ ở đầu màn và 1 cái trước boss chưa?
6. Có **bảng chú thích** ở góc cho các ký hiệu tự đặt thêm chưa?

## Ví dụ một dòng ghi chú
`[2] THUNG LŨNG` · 1 ô = 10m · đường mòn 3m uốn lượn · `RA×2` quay lưng ở △0 · `VỰC 2m` có `NHẢY` · vách `△0 ╫╫ △12` cuối thung lũng, `GỜ1 → GỜ2 → H 5m` · ★ `TP Đỉnh vách` trên đỉnh · `→ BẮT BUỘC LEO`
