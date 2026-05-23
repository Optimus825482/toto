# Futbol Analiz ve Tahmin Metotları — Kapsamlı Referans

Bu doküman, ALGOFOOTBALL dizinindeki tüm kaynaklardan (arast.md, Algorithmic_Football, Algorithmic_Football_Dominance, Futbol Bahis Tahminlerinde Analiz Yöntemleri PDF/PPTX) derlenen futbol analiz ve tahmin metotlarını içerir. Makine öğrenmesi (ML), derin öğrenme (DL) ve yapay sinir ağı tabanlı yöntemler **hariç tutulmuştur**.

---

## 1. Olasılıksal ve İstatistiksel Dağılım Modelleri

| #   | Metot                                              | Kısa Açıklama                                                                                                                                                                           | Veri İhtiyacı      | Güçlü Yön                   |
| --- | -------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------ | --------------------------- |
| 1   | Temel/Bağımsız Poisson Modeli (Maher, 1982)        | Takımın hücum-savunma gücüne göre gol sayısının bağımsız Poisson dağılımına uyduğunu varsayan klasik yaklaşım. Maçın 1-0, 2-1 vb. bitme olasılıklarını hesaplar.                        | Düşük (sadece gol) | Basitlik, hız               |
| 2   | Çifte Poisson Modeli (Double Poisson)              | Her iki takım için iki ayrı bağımsız Poisson denklemi çalıştırılır. Hızlı ve basit, ancak düşük skorlu beraberlikleri (0-0, 1-1) tahmin etmekte zayıf.                                  | Düşük              | Hız                         |
| 3   | Çift Değişkenli Poisson (Bivariate Poisson)        | İki takımın golleri arasındaki korelasyonu/bağımlılığı (kovaryans) matematiksel olarak birbirine bağlar. Yüksek tempolu maçları yakalar.                                                | Orta               | Korelasyon                  |
| 4   | Dixon-Coles Modeli                                 | Düşük skorlu maçlar için ρ düzeltme faktörü (örn. -0.1285) ve zaman zayıflaması (time-decay) ekleyen yaygın model. 0-0 ve 1-1 skorlarını yukarı çeker.                                  | Orta               | Düşük skor hassasiyeti      |
| 5   | Sıfır Şişirilmiş Poisson (ZIP)                     | Aşırı savunmacı maçlardaki 0-0 olasılığını ekstra parametre ile dengeleyen model.                                                                                                       | Düşük              | Savunmacı maçlar            |
| 6   | Köşegeni Şişirilmiş Çift Değişkenli Poisson (DIBP) | Beraberlik olasılıklarını artırmak için köşegen şişirme ağırlığı ekleyen model.                                                                                                         | Orta               | Beraberlik tahmini          |
| 7   | Negatif Binom Modeli                               | Poisson'un varyans kısıtlamasını aşan, aşırı varyansı (overdispersion) modelleyen dağılım.                                                                                              | Düşük              | Aşırı dağılım               |
| 8   | Skellam Dağılım Modeli                             | İki takım arasındaki gol farkını doğrudan tahmin eden model (iki Poisson farkı).                                                                                                        | Düşük              | Gol farkı tahmini           |
| 9   | Sıfır Şişirilmiş Skellam (ZISM)                    | Skellam dağılımına beraberlik olasılığını yükselten düzeltme eklenmiş hali.                                                                                                             | Düşük              | Beraberlik + gol farkı      |
| 10  | Weibull Sayım Modeli + Copula (Frank's Copula)     | Goller arası süreyi Weibull ile modelleyen, skorlar arası korelasyonu Frank's Copula (κ parametresi) ile birleştiren gelişmiş model. Ekstrem gollü liglerde en yüksek doğruluğa ulaşır. | Orta               | Overdispersion + korelasyon |
| 11  | Zamana Bağlı/Dinamik Durum Modelleri               | Takım formlarını random walk, Kalman filtreleri veya Brown hareketi ile dinamik güncelleyen sistemler.                                                                                  | Orta               | Form takibi                 |
| 12  | TILS / Least Squares Rating                        | Maç sonucunu güç farkıyla orantılayan doğrusal en küçük kareler regresyonu.                                                                                                             | Düşük              | Basitlik                    |
| 13  | Çifte Weibull Modeli (Double Weibull)              | Çifte Poisson'a alternatif, gol süreçlerini Weibull dağılımı ile modelleyen yaklaşım. 2017 Tahmin Yarışması'nda kullanılmış.                                                            | Orta               | Esneklik                    |
| 14  | Sıralama Fonksiyonlu Multinom Modeller             | 1-X-2 sonucunu doğrudan modelleyen, beraberliği FIFA sıralama farklarına bağlayan fonksiyonel modeller.                                                                                 | Düşük              | Doğrudan sonuç tahmini      |

---

## 2. Derecelendirme (Rating) Sistemleri

| #   | Metot                                              | Kısa Açıklama                                                                                                                                                                                                | Belirsizlik Ölçümü | Futbola Özgü |
| --- | -------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ | ------------------ | ------------ |
| 15  | Elo Derecelendirme Sistemi                         | Satrançtan futbola uyarlanan, beklenen-gerçek sonuç farkını K-faktörü ile oranlayarak dinamik puan veren klasik sistem. FIFA sıralamasının matematiksel temeli. 1901'den bugüne dinamik güncelleme.          | Yok                | Hayır        |
| 16  | Glicko ve Glicko-2 Sistemleri                      | Elo'ya Derecelendirme Sapması (RD) ve Volatilite (σ) ekleyen sistem. Güç belirsizliğini bir olasılık dağılımı olarak haritalar. τ sabiti 0.3-1.2 arasında optimize edilir. 8 adımlı hesaplama yol haritası.  | Evet (RD + σ)      | Hayır        |
| 17  | TrueSkill / TrueSkill 2                            | Beceriyi Gaussian dağılım olarak alıp Bayesian mantığıyla güncelleyen Microsoft algoritması.                                                                                                                 | Evet               | Hayır        |
| 18  | Pi Derecelendirmeleri (Pi-Ratings)                 | Gol farkını temel alan, iç saha/deplasman gücünü tamamen ayrı formüllerle modelleyen futbola özgü dinamik rating. Çapraz bağlamsal öğrenme ile iç saha performansı deplasman puanını da etkiler. RPS: 0.199. | Kısmen             | Evet         |
| 19  | Berrar Ratingleri                                  | Lojistik fonksiyon (α, β, γ parametreleri) kullanarak ofansif/defansif güçleri ayrı kanallarda işleyen güç göstergesi. Maç sonrası dinamik güncelleme (ω öğrenme katsayısı). RPS: 0.2054 (XGBoost ile).      | Hayır              | Evet         |
| 20  | GAP (Generalized Attacking Performance) Ratingleri | Gol yerine şut, korner gibi nadir olmayan olayları (non-rare events) hesaba katarak 4 ayrı rating (Ha, Hd, Aa, Ad) oluşturan sistem. Pi-Rating üzerine inşa edilmiş.                                         | Hayır              | Evet         |
| 21  | Bradley-Terry-Davidson Modeli                      | İki takımın güç metrikleri oranında zafer olasılığı bulan, Davidson uzantısı ile beraberlik ve ev avantajı parametreli olasılıksal model.                                                                    | Hayır              | Kısmen       |
| 22  | PageRank (Ağ/Sıralama Algoritması)                 | Takımları düğüm, galibiyetleri yönlü kenar olarak tanımlayarak merkeziyet/üstünlük gücünü derecelendiren metot.                                                                                              | Hayır              | Hayır        |

---

## 3. Gelişmiş Futbol Analitiği Metrikleri

| #   | Metot                                           | Kısa Açıklama                                                                                                                                                                                                                                                              | Veri Katmanı             |
| --- | ----------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------ |
| 23  | Beklenen Gol (xG - Expected Goals)              | Şutun mesafesi, açısı, savunma baskısı ve vücut pozisyonuna göre gole dönüşme olasılığını (0-1) hesaplayan popüler model. "Skorbord yalan söyleyebilir, ancak xG söylemez." Ceza sahası içi şans (örn. 0.76) vs dış şut (örn. 0.03) farkını matematiksel olarak kanıtlar.  | Olay Verisi (Event Data) |
| 24  | Beklenen Tehlike (xT - Expected Threat)         | Tüm sahayı bir olasılık matrisine böler. Topun sahada x→y hareketinin gol ihtimalini ne kadar artırdığını ölçen alan tabanlı tehdit modeli. Maç içi hareketlerin sadece %2'si şuttur — xT geri kalan %98'deki görünmez kahramanları ödüllendirir. Karun Singh Mekanizması. | Olay + Takip Verisi      |
| 25  | Dinamik Beklenen Tehlike (DxT)                  | Topsuz oyuncuların anlık konumlarını (tracking data) kullanarak xT'yi gerçek zamanlı güncelleyen model. Savunma genişliğini ve tehdidi anlık hesaplar.                                                                                                                     | Takip Verisi (Tracking)  |
| 26  | Beklenen Asist (xA - Expected Assists)          | Kilit pasın xG hesaplamalarıyla gole dönme şansını hesaplayan kalite göstergesi.                                                                                                                                                                                           | Olay Verisi              |
| 27  | Topta Aksiyon Değeri (OBV) / VAEP               | Her eylemin (pas, müdahale, dripling) gol atma şansını yükseltme ve gol yeme riskini düşürme etkisini ölçen metrikler.                                                                                                                                                     | Olay Verisi              |
| 28  | Beklenen Gol Aksiyonu (xGA)                     | Tüm hücum senaryosunu, pas zincirlerini ve taktiksel akışı hesaba katarak hücum değerini ölçen xG uzantısı.                                                                                                                                                                | Olay Verisi              |
| 29  | Oyuncunun Sınırlandırılmış Shapley Değeri (PRS) | Kooperatif Oyun Teorisi ile atılan goldeki tüm oyuncuların gerçek rol payını matematiksel olarak paylaştıran metot.                                                                                                                                                        | Olay Verisi              |
| 30  | Koşulsuz/Koşullu Hareket Tahmini (CMP)          | VAE mimarilerini baz alıp oyuncunun sahada izlediği önceki rotaya bağlı olarak koşu yolunu tahmin eden metot.                                                                                                                                                              | Takip Verisi             |

---

## 4. Hevristik, Simülasyon ve Hibrit Yaklaşımlar

| #   | Metot                                             | Kısa Açıklama                                                                                                                                                                                      |
| --- | ------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| 31  | Veto Modeli                                       | Kazanma olasılığının rakibin gücü tarafından orantısız bastırılabileceğini (veto) hesaba katan asimetrik hevristik model. Orta-yüksek oranlı maçlardaki gizli değeri bulmada mükemmel kalibrasyon. |
| 32  | Denge Modeli (Balance Model)                      | Veto'nun aksine simetrik; iki takımın güç değişkenlerinin mutlak ortalamasıyla formülize edilen model.                                                                                             |
| 33  | Monte Carlo Simülasyonları (ve MCTS)              | Maçın/turnuvanın on binlerce kez sanal olarak oynatılarak olasılık frekanslarının çıkarıldığı simülasyon tekniği.                                                                                  |
| 34  | Sürekli Zaman / Güç Yasası Modelleri              | Yorgunluğa bağlı performans döngüsünü logaritmik kurallarla (GNSS verisi) kestiren metodolojiler.                                                                                                  |
| 35  | Ajan Tabanlı Modeller (ABM)                       | Farklı davranış stratejilerine sahip ajanların (bahis piyasası dahil) birbirleriyle etkileşimini simüle eden çerçeve. XGBoost ile entegre edilebilir.                                              |
| 36  | Rekabetçi Risk / Sağkalım Analizi                 | Gol atma süreçlerini arıza ömrüne benzeten, zaman modellemesi ile risk tahmini yapan istatistiksel yapı.                                                                                           |
| 37  | Bulanık Mantık (Fuzzy Logic)                      | Keskin sınırları yumuşatarak "çok iyi", "orta" gibi derecelere çeviren, belirsizlikte tahmin yeteneği kazandıran karar destek metodu.                                                              |
| 38  | Kademeli Çoklu Regresyon (Stepwise Regression)    | Değişkenlerin modele teker teker eklenerek/çıkarılarak hedef üzerindeki etkilerinin modellendiği yaklaşım.                                                                                         |
| 39  | Mekansal Hiyerarşik / Bayesci Hiyerarşik Modeller | Oyuncu konum etkilerini (forvet vs bek xG farklılıkları) çoklu seviyelerde iç içe modelleyen Bayesci uyarlamalar.                                                                                  |

---

## 5. Bayesci Dinamik Ağırlıklandırma Teknikleri

| #   | Metot                                         | Kısa Açıklama                                                                                                                                                                                |
| --- | --------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| 40  | Uyumlu Önsel Dağılımlar (Commensurate Priors) | Geçmiş veriden ne kadar bilgi ödünç alınacağına verinin tutarlılığına göre dinamik karar veren Bayesci zaman serisi metodu.                                                                  |
| 41  | Spike-and-Slab Hiperparametreleri             | Ani form değişikliklerine (TD değişimi, transfer dönemi) hızlı tepki verebilen gelişmiş Bayesci teknik.                                                                                      |
| 42  | Hibrit Bayes Ağları (pi-football)             | Uzman bilgisi (moral, sakatlık, yorgunluk) ile istatistiksel veriyi olasılıksal grafik yapıda birleştiren karar mekanizması. Bahis şirketlerinin oranlarını yenebilen nadir yapılardan biri. |
| 43  | FutBA Modeli                                  | Türkiye Süper Ligi için geliştirilmiş, uzman bilgisi + istatistiksel veriyi birleştiren özgün Bayes Ağı modeli. Esnek veri girişi (objektif veya sübjektif).                                 |

---

## 6. Mekansal ve Geometrik Yapılandırma Metotları

| #   | Metot                                              | Kısa Açıklama                                                                                                                      |
| --- | -------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------- |
| 44  | Optimal Taşıma Teorisi / Wasserstein Barisantrları | Oyuncuların mekansal dağılımlarını dengeleyen, oyun stillerini geometrik hacim farklılıklarına göre ayırt eden teorik model.       |
| 45  | Delaunay Üçgenlemesi                               | Oyuncular arasındaki bağlantıları geometrik ve taktiksel olarak en mantıklı şekilde kuran parametresiz graf oluşturma algoritması. |
| 46  | Gabriel Grafikleri                                 | Delaunay'a alternatif, oyuncu yakınlığını farklı geometrik kriterlerle modelleyen ağ oluşturma yöntemi.                            |

---

## 7. Boyut İndirgeme

| 50   | Temel Bileşenler Analizi (PCA)   | Yüzlerce veriden en yüksek varyansı veren temel özellik faktörlerini çıkaran boyut indirgeme metodu. |
| ---- | -------------------------------- | ------------------------------------------------------------ |
| 51   | Kanonik Korelasyon Analizi (CCA) | Hedef değişkenle en yüksek ilişkiyi veren özellik kombinasyonlarını bulan veri madenciliği metodu. |
| 52   | Açık Bilgi Çıkarımı (OpenIE)     | Maç önizleme makalelerinden {varlık, ilişki, varlık} üçlüleri oluşturan bağlamsal NLP modeli. |

---

## 8. Bahis ve Portföy Optimizasyon Modelleri

| #   | Metot                                                             | Kısa Açıklama                                                                                                                                                                                                                                                            | Risk Yönetimi |
| --- | ----------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ | ------------- |
| 53  | Kelly Kriteri                                                     | Beklenen değer (+EV) pozitif olan bahislerde, iflas riskini minimize ederken uzun vadeli bileşik büyümeyi maksimize eden sermaye tahsis formülü: f = (bp − q) / b. Ne kadar bahis yapacağınız, nereye bahis yapacağınız kadar önemlidir.                                 | Evet          |
| 54  | Fraksiyonel Kelly (Fractional Kelly)                              | Saf Kelly çok volatildir — hiçbir tahmin modeli kusursuz değildir. Optimum Kelly değerinin %25 veya %50'sini kullanarak karı korurken sermaye dalgalanmasını ciddi oranda yumuşatır. Model testlerinde iflas olmadan ortalama +%10.17 getiri kanıtlanmıştır.             | Evet (Güçlü)  |
| 55  | Stokastik Difüzyon Araması (SDS) + İkili Matematiksel Programlama | Kombine/Akümülatör bahislerde hangi maç kombinasyonlarının seçilmesi gerektiğini hesaplayan, toplam potansiyel ödeme ile kazanma olasılığını optimize eden kombinatoryal optimizasyon modelleri.                                                                         | Kısmen        |
| 56  | Modern Portföy Teorisi (Markowitz)                                | Hisse senedi piyasalarından uyarlanan, kâr beklentisi ile varyans (risk) arasında optimal dengeyi kurarak bahis portföyü oluşturan finansal model. Riski bağımsız maçlara dağıtarak toplam portföy varyansını minimize eder.                                             | Evet          |
| 57  | Black-Litterman Modeli                                            | Markowitz'in üzerine inşa edilen, piyasa dengesini (bahis oranları) başlangıç noktası alıp modelin kendi tahminlerini "görüş" olarak ekleyen Bayesci portföy optimizasyonu.                                                                                              | Evet          |
| 58  | Overround / Kasa Marjı Kavramı                                    | Bahis şirketlerinin oranlara eklediği matematiksel dezavantaj. Örn: William Hill 2012/13 Premier Lig ortalama kasa marjı %6.1. Kazanmak için spor bilgisini değil, bu marjı yenmeniz gerekir. Tüm olasılıksal modellerin çıktısı bu marjla kıyaslanmalıdır.              | Referans      |
| 59  | Beklenen Değer (+EV) Paradigması                                  | Profesyoneller kimin kazanacağıyla ilgilenmez; sadece oranın gerçek olasılıktan daha mı değerli olduğuna bakar. Amatör: "Hangi takım kazanır?" → İsabet odaklı. Profesyonel: "Sunulan oran, modelimin hesapladığı olasılıktan daha mı değerli?" → Beklenen Değer odaklı. | Strateji      |

---

## 9. Gelişmiş İstatistiksel ve Zaman Serisi Modelleri

| #   | Metot                                                                | Kısa Açıklama                                                                                                                                                                                            |
| --- | -------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| 60  | Skor Yönlendirmeli Modeller (GAS - Generalized Autoregressive Score) | İngiltere ve İtalya liglerindeki ikili maç sonuçlarını tahmin eden, zaman serilerindeki otoregresif yapıları skor bazlı dinamiklerle modelleyen yüksek doğruluklu yaklaşım.                              |
| 61  | Lojistik Regresyon (Logistic Regression)                             | Değişkenler ile maç sonucu arasında lineer ilişki kuran, doğrudan 1-X-2 olasılığını tahmin eden temel sınıflandırıcı. Hızlı ve yorumlanabilir. ML sınıfına da girer ancak istatistiksel temeli güçlüdür. |
| 62  | Doğrusal Diskriminant Analizi (LDA)                                  | Sınıflandırma ve boyut indirgeme için kullanılan klasik istatistiksel model. Spor analitiğinde taktik veya atış türü tahminlerinde kullanılır.                                                           |
| 63  | Çok Değişkenli Uyarlanabilir Regresyon Eğrileri (MARS)               | Doğrusal olmayan verileri esnek eğrilerle eşleyen, basketboldan futbola uyarlanabilen hızlı öğrenen alternatif model.                                                                                    |

---

## 10. Oyuncu Performans Ölçüm Modelleri

| #   | Metot                                                        | Kısa Açıklama                                                                                                                                                                                                                     |
| --- | ------------------------------------------------------------ | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| 64  | Kısmi En Küçük Kareler Yapısal Eşitlik Modellemesi (PLS-SEM) | EA Sports FIFA uzman verilerini baz alarak futbolcuların pozisyonlarına göre değişen performanslarını ve pazar değerlerini ölçen çok değişkenli modelleme sistemi. Doğrulayıcı Tetrad/Kompozit Analizi (CTA/CCA) ile desteklenir. |
| 65  | Veri Zarflama Analizi (DEA) + Meta-sınır Yaklaşımı           | Oyuncuların takımdaki verimlilik skorlarını ve sahadaki optimum oynama pozisyonlarını lig tablosundaki durumlarıyla ilişkilendiren parametrik olmayan (non-parametric) değerlendirme modeli.                                      |
| 66  | İstatistiksel Değer Eşitliği (Karışım Modelleri)             | Amerikan futbolunda pas savunması türlerini (man-zone) ayırt etmek için olasılıksal eşleştirmeler kullanan denetimsiz öğrenme tabanlı istatistiksel model. Futbola uyarlanabilir.                                                 |

---

## 11. Önerilen En Başarılı Kombinasyonlar (ML Hariç)

| #   | Kombinasyon                           | Bileşenler                                                                                                  | Güçlü Yön                                                                     | Kanıtlanmış Sonuç                                              |
| --- | ------------------------------------- | ----------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------- | -------------------------------------------------------------- |
| K1  | İleri İstatistiksel Çözüm             | Weibull Dağılımı + Frank's Copula (κ parametresi) + Commensurate Priors / Spike-and-Slab Bayesci Dinamikler | Overdispersion, negatif/pozitif korelasyon, ani form değişimlerine adaptasyon | Klasik Poisson'un tüm matematiksel kusurlarını giderir         |
| K2  | Veri Zenginleştirilmiş Derecelendirme | xG + GAP Rating (4 ayrı değişken: Ha, Hd, Aa, Ad) + Skellam Dağılımı                                        | Nadir olmayan olaylarla besleme, beraberlik hassasiyeti                       | Düşük skorlu maçlarda yüksek doğruluk                          |
| K3  | Asimetrik Hevristik + Risk            | Veto Modeli + Kelly Kriteri                                                                                 | Rakip gücü bazlı asimetrik tahmin + optimal sermaye yönetimi                  | 10.000 maç simülasyonunda iflas olmadan +%10.17 ROI            |
| K4  | Uzman Destekli Olasılık               | Modifiye Glicko-2 + Hibrit Bayes Ağları (pi-football)                                                       | Belirsizlik ölçümü (RD) + insani/çevresel faktörler                           | Bahis şirketlerinin oranlarını yenebilen nadir yapılardan biri |

---

## 12. Kalibrasyon ve Değer Stratejisi

> _Kaynak: Algorithmic Football Dominance_

| Kavram                        | Açıklama                                                                                                                                                                                                                                  |
| ----------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Kalibrasyon vs İsabet Oranı   | %60 isabet oranına sahip bir model para kaybettirebilirken, mükemmel kalibre edilmiş %54 isabetli bir model milyonlar kazandırabilir. Kritik olan modelin "ne kadar emin olduğu" ile "gerçekte ne kadar haklı olduğu" arasındaki uyumdur. |
| +EV (Pozitif Beklenen Değer)  | Profesyonel yaklaşım: "Hangi takım kazanır?" değil, "Sunulan oran, modelimin hesapladığı olasılıktan daha mı değerli?" sorusunu sorar.                                                                                                    |
| Overround Yenme Zorunluluğu   | Bahis şirketleri geleceği tahmin etmez, riski yönetir. Oranlara eklenen kasa marjını (örn. %6.1) yenmeden uzun vadeli kâr mümkün değildir.                                                                                                |
| Walsh & Joshi (2024) İçgörüsü | Doğru kalibre edilmemiş olasılıklarla yüksek riskli stratejiler kullanmak — ne kadar doğru tahmin yaparsa yapsın — iflasla sonuçlanır.                                                                                                    |

---

## 13. Teşhis Matrisi / Model Seçim Rehberi

> _Kaynak: Algorithmic Football & Algorithmic Football Dominance_

Probleminize ve elinizdeki veriye en uygun modeli seçmek için stratejik rehber:

| Kategori                                      | Girdi Verisi       | Yorumlanabilirlik | Karmaşıklık | En İyi Kullanım                    |
| --------------------------------------------- | ------------------ | ----------------- | ----------- | ---------------------------------- |
| Reyting Sistemleri (Elo, Pi, Glicko-2)        | Sadece Skor        | Çok Yüksek        | Çok Düşük   | Lig Sıralaması, Hızlı Tahminler    |
| İstatistiksel (Poisson, Dixon-Coles, Weibull) | Atılan/Yenen Gol   | Yüksek            | Orta        | Bahis Piyasaları, Skor Dağılımları |
| ML Ağaçları (XGBoost, RF, CatBoost)           | Maç İstatistikleri | Orta              | Yüksek      | Maç Sonucu (1-X-2) Olasılıkları    |
| Derin/Çizge (GNN, Tracking)                   | x-y Koordinatları  | Çok Düşük         | Çok Yüksek  | Taktik İnceleme & Scouting         |

Genişletilmiş Analiz Matrisi (Dominance kaynağından):

| Model Mimarisi     | Veri İhtiyacı       | Hesaplama Maliyeti | Düşük Skor Hassasiyeti | En İyi Kullanım Alanı       |
| ------------------ | ------------------- | ------------------ | ---------------------- | --------------------------- |
| Poisson            | Düşük               | Düşük              | Zayıf                  | Temel Trendler              |
| Dixon-Coles        | Orta                | Düşük              | Güçlü                  | Beraberlik / Alt Ligler     |
| Glicko-2           | Düşük               | Orta               | N/A                    | Güç ve Belirsizlik Takibi   |
| CatBoost / RF      | Yüksek              | Yüksek             | Çok Güçlü              | Kapsamlı Değer Avcılığı     |
| GNN (Çizge Ağları) | Maksimum (Tracking) | Maksimum           | Mükemmel               | Uzamsal Hakimiyet ve Taktik |

Doğruluk vs Yorumlanabilirlik Spektrumu:

```
Güçlü ama Kara Kutu ──────────────────────── Kolay ama Limitli
  Derin Öğrenme (LSTM)                              Elo Reytingi
  GNN (Çizge Ağları)
                        ── Altın Nokta ──
                        XGBoost (SHAP ile)
                        xT Modelleri
                        İki Değişkenli Poisson
```

---

## 14. Veri Derinlik Piramidi (Analitiğin Evrimi)

> _Kaynak: Algorithmic Football_

Veri analitiği, skorlara bakmaktan saniyelik geometriyi anlamaya doğru derinleşmiştir:

| Seviye   | Adı                          | Odak                                                               | Örnek Modeller          |
| -------- | ---------------------------- | ------------------------------------------------------------------ | ----------------------- |
| 1. Makro | Skor Verisi                  | Maçın nasıl bittiği                                                | Elo, Poisson, Pi-Rating |
| 2. Orta  | Olay Verisi (Event Data)     | Maçın nasıl oynandığı — şutlar, pas isabeti                        | xG Modelleri, VAEP      |
| 3. Mikro | Takip Verisi (Tracking Data) | Olayların neden gerçekleştiği — saniye başına oyuncu koordinatları | GNN, xT, DxT            |



---





