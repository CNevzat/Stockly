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
- **Kategoriler ve nitelikler:** Kategori ağacı; ortak nitelikler; üst kategorilerden devralınan, isteğe bağlı nitelik şablonları.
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

31 test: stok/transfer atomikliği, negatif stok engeli, migration, nitelik koruma, arşiv/silme,
CSV/XLSX turu, bozuk yedek koruması, ilk kurulumda geri yükleme, PDF üretimi ve gerçek XAML ekranı.

Liste ve işlem geçmişi mevcut sürümde belleğe yüklenir; çok büyük envanterler için sayfalama henüz yoktur.
Mac ARM64 self-contained uygulamasının yerel açılışı ve DMG bütünlüğü kontrol edilmiştir. Windows x64 self-contained çıktı da oluşturulmuştur.
Windows'ta yerel çalıştırma ve kurucu testi, Intel Mac testi, imzalama/notarization ve son kullanıcı kabul testi henüz tamamlanmamıştır.
Dashboard/grafikler, fotoğraf, barkod, seri numarası, zimmet, muhasebe ve otomatik güncelleme kapsam dışındadır.

Yerel 5.000 ürün testi: ViewModel veri yükleme 25 ms, arama 10 ms. Bu ölçüm ekran çizimini ve gerçek kullanıcı etkileşimini kapsamaz; donanıma/veri yapısına göre değişir.

## Dağıtım öncesi açık kontroller

- Yerel macOS dosya seçicileri: erişilebilirlik otomasyonu kapalı olduğundan otomatik tıklama testi yapılmadı. Dosya seçimi sonucunu alan uygulama komutları test edildi.
- Windows kurucu/çalıştırma: bu Mac üzerinde çalıştırılmadı. GitHub workflow test ve paket üretimine hazır; uzak depo tanımlı olmadığından tetiklenmedi.
- Intel Mac DMG üretildi ve Apple Silicon üzerinde Rosetta ile 5 saniyelik açılış kontrolü geçti; bu, gerçek Intel Mac üzerinde uçtan uca kullanım testi değildir.
- Apple Developer ID/notarization ve Windows yayıncı imzası: sertifika/hesap gerektirir; yerel kimlik kontrolünde geçerli imzalama kimliği bulunmadı.
- Son kullanıcı kabulü: gerçek envanterle kullanım değerlendirmesi yapılmadı. Otomatik testlerin geçmesi bunun yerine geçmez.

## GitHub doğrulama sonucu

[26f8828 commit çalışması](https://github.com/CNevzat/Stockly/actions/runs/47392234756) Windows ve macOS üzerinde başarıyla tamamlandı: derleme, otomatik testler ve paket üretimi geçti.
Yerel workflow güncellemesi, Windows kurucusunun geçici dizine kurulmasını, uygulamanın açılışını ve kaldırma sonrası dış veri dizininin korunmasını da sınar. Bu yeni adım bir sonraki push sonrasında çalışacaktır; henüz geçmiş sonuçlara dahil değildir.
