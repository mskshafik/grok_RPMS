# RPMS — نظام إدارة وصيانة الطرق والمحاور

Arabic, right-to-left ASP.NET Core 8 application for road and corridor pavement maintenance: inventory, condition assessment, planning, execution, and a decision dashboard.

الواجهة عربية بالكامل واتجاهها من اليمين إلى اليسار. المشروع يطبّق وحدات منصة «دروب»: الجرد، تقييم الحالة، التخطيط، التنفيذ، والرؤية والقرار، على بيانات تجريبية لشبكة قريبة من أحياء الرياض.

## Quick start / التشغيل السريع

Requires the .NET 8 SDK.

يلزم ‎.NET 8 SDK.

```bash
cd src/Rpms.Web
dotnet run
```

Open `http://localhost:5080`.

ثم افتح `http://localhost:5080`.

SQLite is the default. On startup the app creates the database, keeps the five login accounts, and imports the Droob operational catalog (network elements, municipalities, districts, contracts, the maintenance plan, and WGS84 geometries) only when `Elements` is empty. The import is idempotent: restarting does not duplicate rows and does not reset passwords. If the catalog stamp changes and the database already has network rows, startup does **not** delete work orders, inspections, complaints, or the network. A destructive reload is `DroobImporter.Apply(db, replaceExisting: true)` only. `NetworkElement.Code` is the GIS join key. `NetworkElement.GeoJson` stores a GeoJSON Feature in EPSG:4326 (`[longitude, latitude]`). The source file geodatabase was UTM zone 38N (`EPSG:32638`).

قاعدة البيانات الافتراضية SQLite في `src/Rpms.Web/rpms.db`. عند التشغيل تُحفظ حسابات الدخول ويُستورد كتالوج دروب التشغيلي مع الحدود الجغرافية بنظام WGS84 فقط إذا كان جدول العناصر فارغاً. إعادة التشغيل لا تكرر الصفوف ولا تغيّر كلمات المرور. تغيّر ختم الكتالوج على قاعدة فيها عناصر لا يحذف أوامر الصيانة ولا الفحوصات ولا البلاغات ولا الشبكة. الاستبدال الكامل يكون باستدعاء `DroobImporter.Apply(db, replaceExisting: true)` فقط. مفتاح الربط الجغرافي هو `NetworkElement.Code`.

Delete `src/Rpms.Web/rpms.db` and start again to reload the catalog into a fresh local file.

لحذف الملف المحلي وإعادة الاستيراد احذف `src/Rpms.Web/rpms.db` ثم أعد التشغيل.

### SQL Server

Set this in `src/Rpms.Web/appsettings.json`:

لاستخدام SQL Server عيّن في `src/Rpms.Web/appsettings.json`:

```json
{
  "Database": { "Provider": "SqlServer" },
  "ConnectionStrings": {
    "SqlServer": "Server=localhost;Database=Rpms;Trusted_Connection=True;TrustServerCertificate=True"
  }
}
```

Leave `Database:Provider` as `Sqlite` to keep the default.

اترك القيمة `Sqlite` للإبقاء على الافتراضي.

### Demo accounts / حسابات التجربة

| Role / الدور | User / الدخول | Password / كلمة المرور |
| --- | --- | --- |
| System admin / مدير النظام | admin | Admin@123 |
| Department manager / مدير إدارة | manager | Manager@123 |
| Engineer / مهندس | engineer | Engineer@123 |
| Inspector / فاحص | inspector | Inspector@123 |
| Viewer / مشاهد | viewer | Viewer@123 |

The viewer can open every screen and cannot save. Plan items and survey batches must be approved by someone other than the person who created them.

المشاهد يرى الشاشات ولا يستطيع الحفظ. اعتماد بنود الخطة ودفعات المسح يتم من شخص غير الذي أنشأها.

### Tests / الاختبار

```bash
dotnet test
```

## Structure / البنية

```
Rpms.sln
src/Rpms.Domain            entities, PCI / PCR / forecast calculations
src/Rpms.Infrastructure   EF Core DbContext (SQLite and SQL Server)
src/Rpms.Web               MVC UI, API, seed data, Arabic RTL views
tests/Rpms.Tests           calculator and duty-separation tests
```

- `src/Rpms.Domain`: الكيانات وحسابات PCI وPCR والتوقع.
- `src/Rpms.Infrastructure`: سياق EF Core لـ SQLite وSQL Server.
- `src/Rpms.Web`: الواجهة وواجهة `/api/v1` والبذرة العربية.
- `tests/Rpms.Tests`: اختبارات الحسابات وفصل المهام.

## What the app covers / ما يغطيه النظام

- Network elements (section, intersection, area, local street), Arabic search, filters, CSV export, GIS import
- Interactive map colored by condition or functional class
- Road assets, inspections, work orders, and intersection-asset survey coverage
- Contracts, element assignments, and expiry alerts
- Field inspections and a PCI calculator following ASTM D6433 steps (deduct, allowable count, corrected deduct value), with area-weighted section PCI
- Survey batches, a data-quality gate, and approval by a different user
- Composite PCR and a separate safety index
- Ten-year forecasts and budget scenarios
- Maintenance recommendations, the annual plan, and budget by municipality
- Preventive schedules that generate work orders
- Complaints with response deadlines by priority
- Work orders with labor, equipment, and material costs; completing an order updates the element record
- Dashboard and six reports with filter, export, and print
- A read-only assistant that answers from the database and does not receive reporter names or phone numbers
- Users, activity log, and settings (deadlines, unit prices, deterioration rates)
- `/api/v1` with a signed-in session or the `X-Api-Key` header

عناصر الشبكة، الخريطة، الأصول، العقود والتعميد، الفحوصات وحاسبة PCI، دفعات المسح، المؤشر المركّب، التوقعات، الخطة، الصيانة الوقائية، البلاغات، أوامر الصيانة، لوحة المؤشرات، التقارير، والمساعد.

PCI deduct curves are an operational approximation of the ASTM procedure, not the licensed ASTM charts. The calculator screen states that.

منحنيات خصم PCI تقريب تشغيلي لخطوات المعيار وليست مخططات ASTM المرخّصة.

Behind an HTTPS reverse proxy such as Cloudflare Tunnel, the app honors `X-Forwarded-For` and `X-Forwarded-Proto`. Auth and antiforgery cookies are `SameSite=Lax` and `Secure` when the forwarded scheme is HTTPS. The app does not redirect HTTP to HTTPS.

خلف نفق HTTPS يقرأ التطبيق ترويستي الوكيل، ولا يعيد توجيه HTTP إلى HTTPS حتى لا تدور حلقة إعادة توجيه.
