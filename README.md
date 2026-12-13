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

SQLite is the default. The file `src/Rpms.Web/rpms.db` is created on first run and, in Development, seeded with demo data. Delete that file and start again in Development to restore the demo data.

قاعدة البيانات الافتراضية SQLite في `src/Rpms.Web/rpms.db`. تُنشأ عند أول تشغيل، وتُبذَر ببيانات التجربة في بيئة التطوير. لحذف البيانات والعودة للبذرة احذف الملف ثم أعد التشغيل في Development.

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

These accounts, the login-page shortcuts, and the default API key are created only in Development, or when `Security:EnableDemoMode` is `true`. Production keeps that flag `false`. Users already stored in the database are left unchanged.

تُنشأ هذه الحسابات واختصارات صفحة الدخول ومفتاح الواجهة الافتراضي في بيئة التطوير فقط، أو عند ضبط `Security:EnableDemoMode` على `true`. الإنتاج يبقي العلم `false`. المستخدمون الموجودون في قاعدة البيانات لا يُمسّون.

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
- `/api/v1` with a signed-in session or the `X-Api-Key` header. The key comes from `Security:ApiKey` or a SHA-256 digest in Settings, and list routes are paged (`page`, `pageSize`, default 50, maximum 200)

عناصر الشبكة، الخريطة، الأصول، العقود والتعميد، الفحوصات وحاسبة PCI، دفعات المسح، المؤشر المركّب، التوقعات، الخطة، الصيانة الوقائية، البلاغات، أوامر الصيانة، لوحة المؤشرات، التقارير، والمساعد.

PCI deduct curves are an operational approximation of the ASTM procedure, not the licensed ASTM charts. The calculator screen states that.

منحنيات خصم PCI تقريب تشغيلي لخطوات المعيار وليست مخططات ASTM المرخّصة.

Behind an HTTPS reverse proxy such as Azure App Service or Cloudflare Tunnel, forwarded headers are applied before HTTPS redirection, so `X-Forwarded-Proto: https` does not loop. Outside Development the app sends HSTS, redirects HTTP to HTTPS, and marks the `rpms.auth` and `rpms.antiforgery` cookies `Secure`. Set `Security__ApiKey` and leave `Security__EnableDemoMode` false in Azure App Settings.

خلف وكيل HTTPS تُقرأ ترويسات التوجيه قبل إعادة التوجيه إلى HTTPS، فلا تدور حلقة إذا كانت `X-Forwarded-Proto` تساوي `https`. خارج بيئة التطوير يُرسل التطبيق HSTS ويعيد توجيه HTTP إلى HTTPS ويضبط الكوكيز `Secure`. في Azure App Settings عيّن `Security__ApiKey` واترك `Security__EnableDemoMode` على `false`.
