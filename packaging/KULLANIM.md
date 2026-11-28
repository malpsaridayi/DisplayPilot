# DisplayPilot 1.3.0 — kullanım

## Kurulum

**Kolay yol:** `DisplayPilot-<sürüm>-setup.exe` dosyasını çalıştırın; sihirbaz yönetici izni istemeden kullanıcıya özel kurar, Başlat menüsüne kısayol ve Ayarlar > Uygulamalar altına kaldırıcı ekler. Kaldırınca profilleriniz ve ayarlarınız silinmez.

**Zip ile:** `DisplayPilot.App.exe` ve `DisplayPilot.Recovery.exe` aynı klasörde kalmalıdır. ZIP dosyasını çıkarıp PowerShell'de `Install-DisplayPilot.ps1` çalıştırın. Kurulum `%LOCALAPPDATA%\Programs\DisplayPilot` içine yapılır ve Başlat menüsüne kısayol eklenir. Kullanıcı profilleri ve kurtarma snapshot'ları `%LOCALAPPDATA%\DisplayPilot` içinde ayrı saklanır.

Taşınabilir kullanım için ZIP'i çıkardığınız klasördeki `DisplayPilot.App.exe` dosyasını doğrudan açabilirsiniz. Framework dependent paket için .NET 10 Desktop Runtime x64 kurulu olmalıdır; portable paket çalışma zamanını içinde taşır.

## Geçiş

Çoklu Ekran, eşleştirdiğiniz tüm monitörleri açar. Monitör Seçimi ile sol, orta ve sağ monitörlerin herhangi bir boş olmayan alt kümesini uygulayabilirsiniz. Yalnız orta veya başka bir monitör alt kümesi açıkken de doğrudan Konsol'a geçebilirsiniz. Konsol TV/HDMI hazırlık penceresi açmadan başlar. TV'nin açık ve PC'ye bağlı girişte olması kullanıcı tarafından sağlanır; uygulama fiziksel TV durumunu algılayamaz. Geçişler yalnızca çalışan oturumun düzenini değiştirir; Windows'un kayıtlı açılış düzenini değiştirmez. Süreli görüntü onayı yoktur.

Windows açılış düzenini yalnızca siz belirlersiniz: istediğiniz düzen etkinken **Ayarlar ve Kurtarma** bölümündeki **Mevcut düzeni açılış için kaydet** düğmesini kullanın (bir veya birkaç monitör, Konsol veya özel düzen olabilir). Açılan karar penceresi neyin kaydedileceğini gösterir. Kaydedilen düzen, siz yenisini kaydedene kadar Windows'un açılış düzeni olarak kalır; sonraki geçişler onu değiştirmez. Fiziksel TV/monitör güç ve kablo durumları açılış davranışını etkileyebilir.

Konsol görüntü yolları doğrulanınca TV ses çıkışı seçilir. Masaüstü'ne döndüğünüzde önceki ses çıkışı geri gelir. TV'nin fiziksel gücü veya HDMI kaynağı uygulama tarafından otomatik değiştirilmez. Steam Big Picture ve Google Home entegrasyonu etkin değildir.

## Güvenli dönüş

Görüntü gelmezse varsayılan `Ctrl+Alt+Shift+F12` kurtarma kısayoluna basın. Kısayol, geçişten hemen önceki çalışan ekran düzenini geri yükler; örneğin yalnız orta monitör açıksa ona döner. Kısayol uygulama çalışırken kullanılabilir ve **Ayarlar ve Kurtarma** bölümünden değiştirilebilir. Doğrulama/kalıcı kayıt başarısızlığı veya uygulama çökmesi durumunda bağımsız kurtarma süreci otomatik geri alma dener. Başarılı kayıt sonrasında süreli otomatik geri dönüş yapılmaz; fiziksel görüntüyü göremiyorsanız kısayolu kullanın. Uygulama yanıt vermiyorsa aynı klasördeki `DisplayPilot.Recovery.exe --restore-last` komutunu yerel Windows oturumunda çalıştırın. Bu araç önceki çalışan snapshot'ı, o kullanılamıyorsa kaydedilmiş Masaüstü snapshot'ını dener. Hiç görüntü yoksa Windows `Win+P` ile Genişlet düzeni seçilebilir.

## Hata kayıtları

Uygulama hata, uyarı ve geri alma olaylarını kendiliğinden yalnızca bu bilgisayardaki `%LOCALAPPDATA%\DisplayPilot\logs` klasörüne yazar. Kayıtlar ağa gönderilmez; 30 günden eski dosyalar silinir. Bir sorunu bildirmek isterseniz o klasördeki güncel `.jsonl` dosyasını paylaşabilirsiniz; cihaz kimlikleri içerir, paylaşmadan önce inceleyin.

## Windows ile başlatma ve çıkış

**Ayarlar ve Kurtarma** bölümünde **Windows oturumunda otomatik başlat** seçilebilir. Başlangıçta uygulama tepside açılır; ekran profili kendiliğinden uygulanmaz. Pencerenin X düğmesi uygulamayı tepsiye gizler. Tamamen kapatmak için tepsi simgesi > **Çıkış** yolunu kullanın.
