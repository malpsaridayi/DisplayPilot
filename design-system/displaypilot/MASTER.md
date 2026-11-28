# DisplayPilot arayüz sistemi

Bu sistem, `ui-ux-pro-max` ürün ve UX rehberindeki masaüstü araç, gerçek zamanlı durum ve erişilebilirlik ilkeleriyle hazırlanmıştır. WPF arayüzünde Windows denetimleri ve klavye kullanımı korunur.

## Görsel dil

- Zemin: `#0B1220`; yüzey: `#141F30`; yükseltilmiş kontrol: `#1B2A40`; sınır: `#344860`.
- Birincil metin: `#F3F7FC`; ikincil metin: `#BDCADD`.
- Eylem ve olumlu durum: `#67E5C3`; uyarı: `#FFD38A`; hata: `#FF8F97`.
- Yazı tipi: Segoe UI. Başlıklar 18–27, gövde 13–14, kısa etiketler 11–12 WPF pikseli.
- Kartlar 16 piksel köşe, 22 piksel iç boşluk ve 16–18 piksel bölüm aralığı kullanır.

## Etkileşim

- Masaüstü ve Konsol geçişleri ilk sıradadır. Özel profiller ikinci sırada, tanılama ve tercihler aşağıdadır.
- Her ekran kartında kimlik, gerçek etkinlik durumu, çözünürlük ve bağlantı görünür. Durum yalnız renkle anlatılmaz.
- İşlem durumu pencere altındaki kalıcı alanda kısa başlık, açıklama ve zamanla gösterilir. Son işlem sonucu 15 saniye korunur.
- Süreli görüntü onayı gösterilmez. Geçişten önceki çalışan düzen kurtarma kısayoluyla geri yüklenir.
- Açılış kaydı kararında varsayılan odak iptal düğmesindedir. Escape iptal eder. Konsol geçişinde TV hazırlık kararı gösterilmez.
- Karar penceresi metne göre yüksekliğini ayarlar; düğmeler açıklamanın altında en az 26 piksel boşlukla kalır.
- Uygulama simgesi başlık, görev çubuğu ve sistem tepsisinde aynı ekran işaretini kullanır. Kaynak: `packaging/Generate-AppIcon.ps1`.

## Güvenlik ve erişilebilirlik

- Klavye odağı görünür ve hiçbir simge tek başına bir eylemi temsil etmez.
- Geçişler sırasında eylemler devre dışı bırakılır; ilerleme gösterilir.
- Kaydırılabilir gövde ve sabit durum alanı, dar pencerede kritik geri bildirimleri görünür tutar.
- Görsel değişiklikler DisplayConfig uygulama ve bağımsız geri alma davranışını değiştirmez.
