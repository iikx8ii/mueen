# مصادر الآخرين / Third-party material

رخصة MIT تخص كود مُعين وحده. ما يلي له شروطه. The MIT license covers Mueen's own code only.

| | المصدر | الشروط |
|---|---|---|
| `data/quran.json.gz`، النص العثماني | [QUL (Tarteel)](https://qul.tarteel.ai/) عبر [quran-validator](https://github.com/yazinsai/quran-validator) | لم تُذكر رخصة صريحة للنص، ويطلب المصدر مراجعة شروطه قبل الاستعمال التجاري. No explicit license for the text; review QUL's terms before commercial use. |
| `data/quran.json.gz`، النص الإملائي للبحث | quran-simple من [alquran.cloud](https://alquran.cloud) عبر [quran-api](https://github.com/fawazahmed0/quran-api) | نص "simple" في alquran.cloud منسوب إلى [Tanzil](https://tanzil.net): CC BY 3.0، مع ذكر المصدر ومنع تغيير النص |
| أسماء السور | [quran-json](https://github.com/risan/quran-json) | CC BY 4.0 |
| `data/hadith.json.gz` | https://github.com/fawazahmed0/hadith-api | Unlicense |
| `fonts/AmiriQuran.ttf`, `ui/fonts/amiri*` | The Amiri Project, https://github.com/aliftype/amiri | SIL OFL 1.1 (`fonts/OFL.txt`) |
| `ui/fonts/readex-pro*` | Readex Pro, https://github.com/ThomasJockin/readexpro | SIL OFL 1.1 |
| WebView2, Newtonsoft.Json, Word interop | NuGet | تُنزَّل وقت البناء ولا توجد هنا / restored at build time |

البحث في المكتبة الشاملة يتم عبر خدمة خارجية (qurangallery.com) لا تتبع هذا المشروع، ولها حدود استعمال.
مُعين ليس تابعًا لمايكروسوفت ولا لأنثروبيك ولا للمكتبة الشاملة ولا للدرر السنية.

## نص القرآن
قوبل النص العثماني آليًا بنص مجمع الملك فهد (رواية حفص) في الحروف والحركات الأساسية، وطريقة المقابلة في `tools/build_data.py`. فُصلت البسملة عن أول آية في السور، ولم يُغيَّر غير ذلك. من وجد خطأ فليفتح Issue.
