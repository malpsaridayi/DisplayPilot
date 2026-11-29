# DisplayPilot 1.4.4 — kullanım

## Kurulum

**Kolay yol:** `DisplayPilot-<sürüm>-setup.exe` dosyasını çalıştırın; sihirbaz yönetici izni istemeden kullanıcıya özel kurar, Başlat menüsüne kısayol ve Ayarlar > Uygulamalar altına kaldırıcı ekler. Kaldırınca profilleriniz ve ayarlarınız silinmez.

**Zip ile:** `DisplayPilot.App.exe` ve `DisplayPilot.Recovery.exe` aynı klasörde kalmalıdır. ZIP dosyasını çıkarıp PowerShell'de `Install-DisplayPilot.ps1` çalıştırın. Kurulum `%LOCALAPPDATA%\Programs\DisplayPilot` içine yapılır ve Başlat menüsüne kısayol eklenir. Kullanıcı profilleri ve kurtarma snapshot'ları `%LOCALAPPDATA%\DisplayPilot` içinde ayrı saklanır.

Taşınabilir kullanım için ZIP'i çıkardığınız klasördeki `DisplayPilot.App.exe` dosyasını doğrudan açabilirsiniz. Framework dependent paket için .NET 10 Desktop Runtime x64 kurulu olmalıdır; portable paket çalışma zamanını içinde taşır.

## Geçiş

Çoklu Ekran, eşleştirdiğiniz tüm monitörleri açar. Monitör Seçimi ile sol, orta ve sağ monitörlerin herhangi bir boş olmayan alt kümesini uygulayabilirsiniz. Yalnız orta veya başka bir monitör alt kümesi açıkken de doğrudan Konsol'a geçebilirsiniz. Konsol TV/HDMI hazırlık penceresi açmadan başlar. TV'nin açık ve PC'ye bağlı girişte olması kullanıcı tarafından sağlanır; uygulama fiziksel TV durumunu algılayamaz. Varsayılan olarak başarıyla doğrulanan her geçiş Windows açılış düzenini de seçilen moda günceller. Süreli görüntü onayı yoktur.

Son başarılı seçiminiz (Çoklu Ekran, Konsol, monitör alt kümesi veya özel profil) sonraki açılışın hedefidir. Windows ayarlarından elle oluşturduğunuz bir düzeni de kaydetmek isterseniz **Ayarlar ve Kurtarma** bölümündeki **Mevcut düzeni açılış için kaydet** düğmesini kullanın. Sonraki başarılı DisplayPilot geçişi bu kaydı yeni modla günceller. Windows farklı bir düzende açılırsa ve **Windows ile başlat** ile **Oturum açınca son seçilen düzeni uygula** açıksa DisplayPilot oturum açıldığında son seçimi yeniden uygular. Fiziksel TV/monitör güç ve kablo durumları açılış davranışını etkileyebilir.

**Monitörlerde açılacak şekilde kapatma eylemini göster** açıkken tepsi menüsünde ayrı bir kapatma komutu görünür. Başarılı normal mod geçişleri, seçilen düzeni Windows açılış kaydına da yazar. Bu yüzden Windows'un normal **Yeniden Başlat** komutu son seçilen düzeni oturum açma ekranında kullanır. TV'de çalışırken bilgisayarı üç monitörle açılacak biçimde kapatmak için tepsideki **Monitörlerde açılacak şekilde kapat** komutunu seçin. Bu komut üç monitör düzenini uygular, açılış kaydını doğrular ve yalnız başarılıysa Windows'a normal kapatma isteği gönderir. Önce açık işlerinizi kaydedin; varsayılan odaklı iptal seçeneğiyle vazgeçebilirsiniz. Windows'un normal **Kapat** komutu TV modunda kullanılırsa açılış ekranının TV'de görünmesi mümkündür; özel komutu kullanın. Fiziksel TV'nin açık ve doğru HDMI girişinde olması Konsol düzeni için hâlâ gereklidir. Kapatma başka bir uygulama tarafından engellenirse monitörler açık kalır; tekrar Konsol'a geçebilirsiniz.

Konsol görüntü yolları doğrulanınca TV ses çıkışı seçilir. Masaüstü'ne döndüğünüzde önceki ses çıkışı geri gelir. TV'nin fiziksel gücü veya HDMI kaynağı uygulama tarafından otomatik değiştirilmez. Steam Big Picture ve Google Home entegrasyonu etkin değildir.

## Güvenli dönüş

Görüntü gelmezse varsayılan `Ctrl+Alt+Shift+F12` kurtarma kısayoluna basın. Kısayol, geçişten hemen önceki çalışan ekran düzenini geri yükler; örneğin yalnız orta monitör açıksa ona döner. Kısayol uygulama çalışırken kullanılabilir ve **Ayarlar ve Kurtarma** bölümünden değiştirilebilir. Doğrulama/kalıcı kayıt başarısızlığı veya uygulama çökmesi durumunda bağımsız kurtarma süreci otomatik geri alma dener. Başarılı kayıt sonrasında süreli otomatik geri dönüş yapılmaz; fiziksel görüntüyü göremiyorsanız kısayolu kullanın. Uygulama yanıt vermiyorsa aynı klasördeki `DisplayPilot.Recovery.exe --restore-last` komutunu yerel Windows oturumunda çalıştırın. Bu araç önceki çalışan snapshot'ı, o kullanılamıyorsa kaydedilmiş Masaüstü snapshot'ını dener. Hiç görüntü yoksa Windows `Win+P` ile Genişlet düzeni seçilebilir.

## Hata kayıtları

Uygulama hata, uyarı ve geri alma olaylarını kendiliğinden yalnızca bu bilgisayardaki `%LOCALAPPDATA%\DisplayPilot\logs` klasörüne yazar. Kayıtlar ağa gönderilmez; 30 günden eski dosyalar silinir. Bir sorunu bildirmek isterseniz o klasördeki güncel `.jsonl` dosyasını paylaşabilirsiniz; cihaz kimlikleri içerir, paylaşmadan önce inceleyin.

## Windows ile başlatma ve çıkış

**Ayarlar ve Kurtarma** bölümünde **Windows oturumunda otomatik başlat** seçilebilir. Başlangıçta uygulama tepside açılır ve açılış politikasını uygular. Pencerenin X düğmesi uygulamayı tepsiye gizler. Tamamen kapatmak için tepsi simgesi > **Çıkış** yolunu kullanın.

## Telefondan kontrol (isteğe bağlı)

**Ayarlar ve Kurtarma > Uzaktan kontrol** bölümünden açılır; varsayılan olarak kapalıdır. Açıkken DisplayPilot, yalnızca yerel ağdan (özel IP adresleri) gelen isteklere HTTPS ile cevap verir; internete açılmaz.

1. **Telefon eşleştir** düğmesine basın; ekranda QR kod ve 3 dakika geçerli bir kod çıkar.
2. Telefonun kamerasıyla QR kodu okutun, tarayıcıda açılan sayfada sertifika uyarısını bir kez kabul edin (bu bilgisayarın kendi sertifikasıdır) ve telefona bir ad verin.
3. Bilgisayarda çıkan **Bu telefona izin verilsin mi?** penceresinde yalnızca kendi telefonunuza **İzin ver** deyin.

Telefondan Çoklu Ekran, Konsol ve özel düzenlere geçebilir, durumu görebilir ve önceki düzene dönebilirsiniz. Açılış düzeni, profil silme veya ad değiştirme ve ekran eşleştirme yalnızca bilgisayardan yapılır. Telefon arayüzünün dilini sayfanın altındaki seçiciden değiştirebilirsiniz. Sayfa ilk dokunuşta tam ekrana geçer (üstteki düğmeyle açılıp kapanır). Adres çubuğu olmayan gerçek bir uygulama olarak yüklemek için sayfanın altındaki bağlantıdan bu bilgisayarın yerel kök sertifikasını indirip Android'de **CA sertifikası** olarak kurun, sonra tarayıcı menüsünden **Uygulamayı yükle**'yi seçin. Kök sertifika yalnızca özel ağ adresleri için geçerlidir ve özel anahtarı telefona verilmez. Eşleşmiş telefonlar aynı bölümden tek tek kaldırılır. Windows Güvenlik Duvarı ilk seferde izin isteyebilir; özel ağlara izin verin.

## Güncelleme

Sol alttaki **sürüm numarasına** tıklayın. DisplayPilot yeni sürümü GitHub'dan denetler; varsa sorar, kurulum dosyasını indirir, yayınlanan SHA-256 değeriyle doğrular, sessizce kurar ve yeniden açılır. Profilleriniz ve ayarlarınız korunur. Uygulama kendiliğinden ağa çıkmaz; yalnızca bu düğmeye bastığınızda GitHub'a bağlanır.
