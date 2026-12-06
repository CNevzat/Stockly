# Stockly

Windows ve macOS için Türkçe, tek bilgisayarda çalışan yerel envanter uygulaması.
Sürüm: **0.1.0 — geliştirme sürümü**. Sunucu, hesap veya Docker gerektirmez.

## Çalıştırma

.NET 10 SDK ile çözümü Rider'da açın ve `Stockly.Desktop` projesini çalıştırın.

```sh
dotnet restore Stockly.sln
dotnet run --project src/Stockly.Desktop
dotnet test Stockly.sln -c Release
```

Bu çalışma ortamında SDK `~/.dotnet/dotnet` konumundadır. Terminalde bulunmuyorsa:

```sh
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$DOTNET_ROOT:$PATH"
```

İlk açılışta sıfırdan başlayın veya `.stocklybackup` dosyasını geri yükleyin.
CSV/Excel ile başlamak için boş envanter oluşturup **Veri dosyaları** sekmesini açın.

## Kullanım

- **Envanter:** Ürün oluşturma/düzenleme, otomatik kod, not, kategori, serbest metin nitelikleri, arama ve filtreler.
- **Kategoriler ve nitelikler:** Kategori ağacı ve ortak nitelik adları. Nitelik değerleri yalnız ürüne aittir; kategori şablonu arayüzü ve otomatik alan ekleme kaldırılmıştır.
- **Konumlar:** Depo/dolap/raf gibi sınırsız seviyede konum ağacı; belirtilmemiş konum seçeneği.
- **Stok:** Ürün seçip ekleme, azaltma, taşıma veya sayım düzeltmesi yapın. Sayım, seçili konumun yeni adedidir; diğer işlemler değişen adedi alır. Miktarlar tam sayıdır, negatif stok engellenir.
- **Arşiv:** Yalnızca toplam adedi sıfır olan ürün arşivlenir. Arşiv filtresinden geri çıkarılabilir veya onayla ürün ve tüm geçmişi kalıcı silinebilir.
- **Veri dosyaları:** Manuel tam yedek, geri yükleme, CSV/Excel/PDF çıktısı ve CSV/Excel önizlemeli toplu ekleme.

Ürün üzerinde yeni nitelik oluşturmak mevcut form taslağını korur. Arama, ürünler arası geçiş ve stok işlemleri sırasında ürün taslakları bellekte korunur; kalıcı kayıt için Ürünü kaydet kullanılmalıdır. Taslaklar uygulama kapatılınca saklanmaz; kaydedilmemiş ürün değişikliği varsa çıkış ve geri yükleme öncesinde onay istenir. Değişiklikleri geri al düğmesi seçili ürün formunu kayıtlı haline döndürür. Kategori değişikliği eski nitelik değerlerini silmez.
Ürünün kategori filtresi üst kategorinin alt kategorilerini de kapsar; konum filtresi alt konumları ve pozitif adetleri kapsar.
Dışa aktarma, ekrandaki filtrelere uyan ürünlerin **tüm konumlarını** içerir.

Kategori ve konum adlarında `/` hiyerarşi ayırıcısı olduğu için kullanılamaz. Bir öğe kendi altına taşınamaz.
Dolu kategori/konumlar silinmez. İşlem geçmişinde kullanılan konumlar, geçmişi korumak için silinmez; yeniden adlandırılabilir veya taşınabilir.
Kullanılan nitelikleri silmeden önce ürün ve kategori bağlantılarını kaldırın. Şablondan kaldırma mevcut ürün değerlerini silmez.

## Dosya şablonu

Uygulamadan boş CSV veya XLSX şablonu indirin. Excel için yalnız `.xlsx` desteklenir.

| Sütun | Kural |
| --- | --- |
| Kod | Boşsa otomatik üretilir. Aynı ürünün farklı konumları için dosyada ortak kod kullanılır. |
| Ad | Zorunlu; en fazla 200 karakter. |
| Kategori | `Alet / Pense` gibi yol; boşsa kategorisiz. |
| Konum | `Atölye / Dolap / Raf` gibi yol; boşsa belirtilmemiş. |
| Adet | Sıfır veya pozitif tam sayı. |
| Not | İsteğe bağlı. |
| Nitelik:Cins | İsteğe bağlı serbest metin. İstediğiniz sayıda `Nitelik:Ad` sütunu ekleyebilirsiniz. |

CSV, UTF-8 (BOM dahil), noktalı virgül ayrımlıdır. Excel'de formül yerine sabit değer kullanın.
CSV çıktısındaki formül benzeri metinler güvenli metne çevrilir; Stockly bunları içe alırken geri çözer.

Önizleme hiçbir veri yazmaz. Yeni kategori/konum/nitelikler ve hatalı satırlar gösterilir.
**Tek hata bile varsa aktarım yapılmaz.** Onaylanan aktarım tek veritabanı işlemiyle tamamlanır.
Mevcut ürün kodu reddedilir. Aynı ürün–konum satırı tekrarlanamaz.
Dosyada aynı kodun ürün adı, kategori, not ve nitelik değerleri tutarlı olmalıdır.

## Yedekleme ve veri konumu

Yedekleme tamamen manueldir. `.stocklybackup`, SQLite Backup API ile alınan tutarlı veritabanı ve
sürüm/SHA-256 bilgili `manifest.json` içeren ZIP arşividir. Desteklenen yedek veritabanı üst sınırı 512 MB'dir.

Geri yükleme birleştirme yapmaz: mevcut verinin yerini alır. Önce yedek al / geri yükle / iptal seçenekleri sunulur.
Dosya bütünlüğü, ilişkiler ve migration uyumu geçici kopyada kontrol edilir. Geçerli eski şema geçici kopyada yükseltilir;
canlı veriye ancak doğrulama başarılıysa SQLite'ın atomik kopyalama işlemi uygulanır. Otomatik yedek oluşturulmaz.

Veriler .NET `LocalApplicationData` dizini altındaki `Stockly/Data/stockly.db` dosyasındadır;
teknik hata kayıtları `Stockly/Logs` içindedir. Uygulama dosyalarından ayrıdır.
Geliştirme/test için `STOCKLY_DATA_DIR` ortam değişkeniyle ayrı bir veri kökü kullanılabilir.
Aynı veri kökü için ikinci uygulama örneği engellenir.

## Mimari ve teknoloji

- **Domain:** Ürün ve envanter varlıkları.
- **Application:** Servis arayüzleri, aktarım modelleri, FluentValidation.
- **Infrastructure:** EF Core 10 + SQLite, migration'lar, atomik stok işlemleri, CsvHelper, ClosedXML, QuestPDF, ZIP yedekleri.
- **Desktop:** Avalonia 12, XAML, CommunityToolkit.Mvvm, Fluent tema, Serilog.
- **Tests:** xUnit, geçici gerçek SQLite veritabanları ve Avalonia headless ekran testi.

Paket sürümleri proje dosyalarında sabittir. SQLite şeması açılışta EF Core migration'larıyla güncellenir.

```sh
dotnet tool restore
dotnet ef migrations add MigrationName --project src/Stockly.Infrastructure
```

## Paketleme

Mac üzerinde:

```sh
bash scripts/package-macos.sh osx-arm64
# Intel Mac için:
bash scripts/package-macos.sh osx-x64
```

`artifacts/<rid>/Stockly.app` ve DMG üretilir. DMG'yi açıp uygulamayı Applications klasörüne kopyalayabilirsiniz.
Mac paketi yerel geliştirme için ad-hoc imzalanır; Apple Developer ID imzası/notarization içermez.

Windows üzerinde .NET SDK ve Inno Setup 6 ile:

```powershell
./scripts/package-windows.ps1
```

Windows kurucusu kullanıcı hesabına yükler. Veritabanı kurulum dizini dışındadır ve kaldırmada korunur.
Self-contained paketlerde kullanıcının .NET kurması gerekmez. Paketler bu aşamada yayıncı sertifikasıyla imzalı değildir.
QuestPDF Community lisansı öğrenme/portföy kullanımı için yapılandırılmıştır; üretim dağıtımından önce lisans uygunluğu tekrar kontrol edilmelidir.

GitHub Actions yapılandırması Windows ve macOS üzerinde derleme/test için hazırdır; yerel çalışma bu uzak işleri tetiklemez.

## Doğrulama ve sınırlar

40 test: stok/transfer atomikliği, negatif stok engeli, migration, nitelik koruma, arşiv/silme,
CSV/XLSX turu, bozuk yedek koruması, ilk kurulumda geri yükleme, PDF üretimi ve gerçek XAML ekranı. Yeni testler atomik ürün/lokasyon/nitelik kaydını, fotoğraf ekleme/değiştirme/kapak seçimini, görsel dosya doğrulamasını, fotoğraflı yedeği ve eski şemadan geçişi kapsar.

Ürünler 12, tanım listeleri, lokasyon bakiyeleri ve işlem geçmişi 20 kayıtlık sayfalarda gösterilir. Sayfalama şu an bellekteki envanter üzerinden yapılır; veritabanı sorgusu düzeyinde sayfalama henüz yoktur. Tam fotoğraflar yalnız ürün açıldığında, kapak küçük resimleri yalnız görünür ürün sayfası için yüklenir.
Mac ARM64 self-contained uygulaması ve DMG paketi üretildi; DMG bütünlüğü doğrulandı. İlk denemelerde görülen Avalonia RenderTimer -6661 hatası, sonraki kontrolde uygulama kodu değiştirilmeden tekrarlanmadı. Güncel ARM64 paketi geçici veri diziniyle 5 saniye boyunca çalıştı. Bu kontrol gerçek kullanıcı işlemlerini ve yerel dosya seçicilerini kapsamaz. Windows x64 self-contained yayın da başarıyla üretildi; yeni sürümün Windows çalıştırma/kurucu testi henüz yapılmadı.
Bu değişikliklerin Windows testi için yeni CI çalışması gerekir. Gerçek Intel Mac testi, imzalama/notarization ve son kullanıcı kabul testi henüz tamamlanmamıştır.
Dashboard/grafikler, barkod, seri numarası, zimmet, muhasebe ve otomatik güncelleme kapsam dışındadır.

5.000 ürünle yükleme, sayfalama ve arama testi vardır. Bu kontrol gerçek kullanıcı etkileşiminin ve büyük fotoğraf arşivleriyle performans ölçümünün yerine geçmez.

## Dağıtım öncesi açık kontroller

- Yerel macOS dosya seçicileri: erişilebilirlik otomasyonu kapalı olduğundan otomatik tıklama testi yapılmadı. Dosya seçimi sonucunu alan uygulama komutları test edildi.
- Windows kurucu/çalıştırma: önceki sürüm için GitHub Actions üzerinde geçti; yeni yerel değişiklikler henüz uzak CI ile doğrulanmadı.
- Intel Mac DMG üretildi ve Apple Silicon üzerinde Rosetta ile 5 saniyelik açılış kontrolü geçti; bu, gerçek Intel Mac üzerinde uçtan uca kullanım testi değildir.
- Apple Developer ID/notarization ve Windows yayıncı imzası: sertifika/hesap gerektirir; yerel kimlik kontrolünde geçerli imzalama kimliği bulunmadı.
- Son kullanıcı kabulü: gerçek envanterle kullanım değerlendirmesi yapılmadı. Otomatik testlerin geçmesi bunun yerine geçmez.

## GitHub doğrulama sonucu

[26f8828 commit çalışması](https://github.com/CNevzat/Stockly/actions/runs/47392234756) Windows ve macOS üzerinde başarıyla tamamlandı: derleme, otomatik testler ve paket üretimi geçti.
[b87c774 commit çalışmasında](https://github.com/CNevzat/Stockly/actions/runs/47394048685) Windows kurulumu, açılışı ve kaldırma sonrası dış veri dizininin korunması da geçti. Bu sonuç yeni yerel ürün/fotoğraf arayüzü değişikliklerini kapsamaz.

## Sadeleştirilmiş menü düzeni

Sol menü: Ürünler, Kategoriler, Lokasyonlar, Nitelikler ve Dosya işlemleri.
Kategoriler ve Lokasyonlar menülerinde ana kayıtlar ile alt kayıtlar ayrı sekmelerdedir. Alt kayıt oluşturmak için önce mevcut bir üst kayıt seçilir.
Tanım ekranlarında liste → seç → Düzenle/Sil akışı kullanılır; Ekle ayrı bir Kaydet/İptal formu açar.
Ürünler ayrı, fotoğraflı kart sayfasında gösterilir. Karttan salt okunur ürün detayına girilir; Düzenle ve Stok işlemi düğmeleri ilgili formu açar. Ürün bilgileri → İleri → Stok ve lokasyonlar → Ürünü oluştur/Güncelle akışı kullanılır. İleri kayıt yapmaz; yeni ürün, nitelik değerleri, fotoğraflar ve başlangıç adetleri son adımda tek transaction içinde kaydedilir. Boş nitelik değeri kabul edilmez. Kategori ve lokasyon tanımları ise kendi Oluştur düğmeleriyle hemen kaydedilir.

Aynı ürün birden çok lokasyon bakiyesine sahip olabilir. Örneğin 10 pense: Atölye 3 + Konumu belirtilmemiş 7. Taşı işlemi toplamı değiştirmeden dağılımı değiştirir. Yeni alt kategori/lokasyon oluşturmak hiçbir ürünü veya adedi otomatik taşımaz. Filtrelerde alt kayıtların dahil edilmesi seçilebilir.

Filtreler: metin (ad/kod/açıklama/nitelik), kategori, lokasyon, toplam adet aralığı, ekleme tarihi aralığı ve arşiv. Dışa aktarma yalnız görünen sayfayı değil, filtreye uyan tüm ürünleri kapsar. Eski ürünlerin bilinmeyen ekleme tarihi boş kalır; tarih aralığı filtrelerinde gösterilmez.

Ürün başına en fazla 8 JPEG/PNG, dosya başına 10 MB ve 20 megapiksel kabul edilir. İçerik gerçek görsel kod çözücüsüyle doğrulanır, yön bilgisi uygulanır ve görsel yeniden kodlanır; EXIF metaverisi taşınmaz. Fotoğraf ekle/değiştir/kaldır ve kapak seçimi ürün kaydında uygulanır. Veritabanındaki fotoğraflar `.stocklybackup` yedeğine dahildir. CSV/Excel/PDF liste dışa aktarımları fotoğrafları taşımaz. Yedek veritabanı sınırı 8 GB'dır.

`ProductPhotosAndCreatedDate` migration'ı fotoğraf tablosunu ve nullable ekleme tarihini ekler. Önceki yedekler geri yüklenirken göç uygulanır; mevcut ürün nitelikleri korunur. Eski kategori şablon tabloları şema uyumluluğu için tutulur fakat ürün formuna alan eklemez.

Yedekleme, dışa aktarma ve içe aktarma ayrı sekmelerdedir.

## Tekrarlanabilir macOS açılış kontrolü

Paketi oluşturduktan sonra açık bir macOS masaüstü oturumunda çalıştırın:

```bash
python3 scripts/test-macos-startup.py
# Farklı paketi kontrol etmek için:
python3 scripts/test-macos-startup.py --app artifacts/osx-x64/Stockly.app
```

Kontrol, CoreGraphics üzerinden aktif ekranı sorgular; ekran yoksa doğrulanamadığını bildirerek kod 2 ile çıkar. Uygulama ayrı, geçici bir veri diziniyle açılır ve 5 saniye sonra kapatılır; mevcut envanter kullanılmaz. Erken kapanma kod 1, başarılı açılış kod 0 döndürür. Bu kontrol uçtan uca kullanıcı kabul testi değildir.

CI artık her işletim sistemi için ürün listesi, ürün detayı ve kategori ekranı görüntülerini `UI-screenshots-*` artifact'ine kaydeder. macOS paketinin ad-hoc imzası ve DMG bütünlüğü de kontrol edilir. Windows kurulum/açılış/kaldırma kontrolü mevcut workflow'da yer alır. Bu yerel workflow değişiklikleri ancak commit/push sonrasında uzak ortamda çalışır.
