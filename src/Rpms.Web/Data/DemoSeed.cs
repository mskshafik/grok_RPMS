using Microsoft.AspNetCore.Identity;

namespace Rpms.Web.Data;

public static class DemoSeed
{
    /// <summary>
    /// Loads the demonstration network. Demo accounts and the default API key are
    /// inserted only when <paramref name="enableDemoAccounts"/> is true and the
    /// database has no users yet. Existing users are never updated.
    /// </summary>
    public static void Run(AppDbContext db, bool enableDemoAccounts)
    {
        if (!enableDemoAccounts || db.Users.Any()) return;

        var today = Clock.Today;
        var now = Clock.Now;
        var hasher = new PasswordHasher<AppUser>();

        AppUser User(string name, string full, string password, AppRole role)
        {
            var user = new AppUser { UserName = name, FullName = full, Role = role, IsActive = true, CreatedAt = now };
            user.PasswordHash = hasher.HashPassword(user, password);
            return user;
        }

        var admin = User("admin", "مدير النظام", "Admin@123", AppRole.Admin);
        var manager = User("manager", "م. خالد العتيبي", "Manager@123", AppRole.Manager);
        var engineer = User("engineer", "م. سارة الدوسري", "Engineer@123", AppRole.Engineer);
        var inspector = User("inspector", "فهد القحطاني", "Inspector@123", AppRole.Inspector);
        var viewer = User("viewer", "نورة الشهري", "Viewer@123", AppRole.Viewer);
        db.Users.AddRange(admin, manager, engineer, inspector, viewer);

        db.Settings.AddRange(
            new SettingEntry { Key = "sla.critical", Value = "1" },
            new SettingEntry { Key = "sla.high", Value = "3" },
            new SettingEntry { Key = "sla.medium", Value = "7" },
            new SettingEntry { Key = "sla.low", Value = "14" },
            new SettingEntry { Key = "survey.staleMonths", Value = "24" },
            new SettingEntry { Key = "forecast.rate.A", Value = "2.5" },
            new SettingEntry { Key = "forecast.rate.B", Value = "3.2" },
            new SettingEntry { Key = "forecast.rate.C", Value = "4.2" },
            new SettingEntry { Key = "forecast.rate.D", Value = "5.2" },
            new SettingEntry { Key = ApiKeys.SettingKey, Value = ApiKeys.Hash("rpms-demo-key-2026") },
            new SettingEntry { Key = "org.name", Value = "إدارة الطرق والمحاور" },
            new SettingEntry { Key = "org.subtitle", Value = "نظام إدارة وصيانة الطرق والمحاور" });

        var sectorNames = new[] { "قطاع الشمال", "قطاع الشرق", "قطاع الوسط", "قطاع الغرب", "قطاع الجنوب" };
        var sectors = sectorNames.Select(n => new Sector { Name = n }).ToList();
        db.Sectors.AddRange(sectors);
        db.SaveChanges();

        var sectorBy = new Dictionary<string, Sector>
        {
            ["الشمال"] = sectors[0],
            ["الشرق"] = sectors[1],
            ["الوسط"] = sectors[2],
            ["الغرب"] = sectors[3],
            ["الجنوب"] = sectors[4]
        };

        (string Name, string Sector, double Lat, double Lng, string[] Districts)[] towns =
        {
            ("نمار", "الغرب", 24.63, 46.68, new[] { "طويق", "نمار" }),
            ("الحزم", "الجنوب", 24.58, 46.72, new[] { "الحزم" }),
            ("العوالي", "الجنوب", 24.56, 46.64, new[] { "العوالي" }),
            ("البطحاء", "الوسط", 24.64, 46.71, new[] { "البطحاء", "الديرة" }),
            ("الحائر", "الجنوب", 24.49, 46.78, new[] { "الحائر" }),
            ("الروضة", "الشرق", 24.73, 46.77, new[] { "الروضة", "الريان" }),
            ("السلي", "الشرق", 24.67, 46.86, new[] { "السلي" }),
            ("الشرق", "الشرق", 24.75, 46.82, new[] { "النسيم", "الروابي" }),
            ("الشفا", "الجنوب", 24.55, 46.69, new[] { "الشفا" }),
            ("الشمال", "الشمال", 24.82, 46.70, new[] { "النرجس", "الياسمين" })
        };

        var munis = new Dictionary<string, Municipality>();
        var districts = new Dictionary<(string Muni, string Dist), District>();
        foreach (var town in towns)
        {
            var muni = new Municipality
            {
                Name = town.Name,
                SectorId = sectorBy[town.Sector].Id,
                CenterLat = town.Lat,
                CenterLng = town.Lng
            };
            db.Municipalities.Add(muni);
            db.SaveChanges();
            munis[town.Name] = muni;
            foreach (var name in town.Districts)
            {
                var district = new District { Name = name, MunicipalityId = muni.Id };
                db.Districts.Add(district);
                districts[(town.Name, name)] = district;
            }
        }
        db.SaveChanges();

        db.Teams.AddRange(
            new FieldTeam { Name = "فريق الغرب", MunicipalityId = munis["نمار"].Id },
            new FieldTeam { Name = "فريق الجنوب", MunicipalityId = munis["الحزم"].Id },
            new FieldTeam { Name = "فريق الوسط", MunicipalityId = munis["البطحاء"].Id },
            new FieldTeam { Name = "فريق الشرق", MunicipalityId = munis["الروضة"].Id },
            new FieldTeam { Name = "فريق الشمال", MunicipalityId = munis["الشمال"].Id });

        db.UnitPrices.AddRange(
            new UnitPrice { Treatment = TreatKind.CrackSeal, Name = "إغلاق تشققات", PricePerM2 = 12, IsActive = true },
            new UnitPrice { Treatment = TreatKind.ThinOverlay, Name = "طبقة سطحية رقيقة", PricePerM2 = 28, IsActive = true },
            new UnitPrice { Treatment = TreatKind.MillOverlay, Name = "كشط وإعادة سفلتة", PricePerM2 = 65, IsActive = true },
            new UnitPrice { Treatment = TreatKind.Reconstruction, Name = "إعادة إنشاء", PricePerM2 = 190, IsActive = true },
            new UnitPrice { Treatment = TreatKind.Patching, Name = "ترقيع حفر", PricePerM2 = 40, IsActive = true },
            new UnitPrice { Treatment = TreatKind.Preventive, Name = "صيانة وقائية", PricePerM2 = 15, IsActive = true },
            new UnitPrice { Treatment = TreatKind.Monitor, Name = "مراقبة", PricePerM2 = 0, IsActive = true });
        db.SaveChanges();

        var lines = NetworkRows.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var elements = new List<NetworkElement>();
        int index = 0;
        foreach (var line in lines)
        {
            var p = line.Split(';');
            var muni = munis[p[3]];
            var district = districts[(p[3], p[4])];
            decimal len = decimal.Parse(p[8], System.Globalization.CultureInfo.InvariantCulture);
            decimal width = decimal.Parse(p[9], System.Globalization.CultureInfo.InvariantCulture);
            decimal area = decimal.Parse(p[10], System.Globalization.CultureInfo.InvariantCulture);
            if (area <= 0) area = len > 0 && width > 0 ? Math.Round(len * width * 1000m, 0) : 1000m;
            decimal? udi = p[12] == "-" ? null : decimal.Parse(p[12], System.Globalization.CultureInfo.InvariantCulture);
            var kind = p[1] switch { "S" => ElementKind.Section, "I" => ElementKind.Intersection, "G" => ElementKind.Region, _ => ElementKind.LocalStreet };
            var element = new NetworkElement
            {
                Code = p[0],
                Kind = kind,
                Class = Enum.Parse<RoadClass>(p[2]),
                MunicipalityId = muni.Id,
                DistrictId = district.Id,
                SectorId = muni.SectorId,
                Name = p[5],
                FromPoint = p[6],
                ToPoint = p[7],
                LengthKm = len,
                WidthM = width,
                AreaM2 = area,
                LaneCount = int.Parse(p[11]),
                Surface = SurfaceKind.Asphalt,
                Status = p[0] is "LS-09" or "INT-08" ? OpStatus.Inactive : OpStatus.Active,
                Lat = muni.CenterLat + (index % 5) * 0.007,
                Lng = muni.CenterLng + (index % 4) * 0.009,
                Notes = p[0].StartsWith("DEMO") ? "بيانات تجريبية للعرض والاختبار." : ""
            };
            ElementCondition.SetGis(element, udi);
            db.Elements.Add(element);
            elements.Add(element);
            bool east = element.Name.Contains("شرق") || element.Name.Contains("الخرج") || element.Name.Contains("الدمام");
            if (kind is ElementKind.Section or ElementKind.LocalStreet)
            {
                int lanes = Math.Max(1, element.LaneCount);
                for (int i = 1; i <= lanes; i++)
                {
                    db.Lanes.Add(new Lane
                    {
                        Element = element,
                        Number = i,
                        Direction = east ? (i % 2 == 0 ? LaneDir.Westbound : LaneDir.Eastbound) : (i % 2 == 0 ? LaneDir.Southbound : LaneDir.Northbound),
                        Use = LaneUse.Through,
                        WidthM = width > 0 ? Math.Round(width / lanes, 2) : 3.5m,
                        ConditionNote = "لم يُفحص"
                    });
                }
            }
            index++;
        }
        db.SaveChanges();
        var by = elements.ToDictionary(e => e.Code);

        void Samples(string code, int count)
        {
            for (int i = 1; i <= count; i++)
                db.Samples.Add(new SampleUnit { ElementId = by[code].Id, Code = "S" + i, AreaM2 = 225, IsRequired = true });
        }
        Samples("DEMO-01", 3);
        Samples("DEMO-02", 2);
        Samples("R-0001", 3);
        Samples("R-0005", 2);

        Inspection Inspect(string code, string sample, double area, DateTime when, params (int Code, string Sev, double Qty)[] items)
        {
            var result = PciMath.Compute(area, items.Select(i => (i.Code, i.Sev, i.Qty)));
            var inspection = new Inspection
            {
                ElementId = by[code].Id,
                SampleCode = sample,
                SampleAreaM2 = (decimal)area,
                Pci = (decimal)result.Pci,
                Band = result.Band,
                InspectedAt = when,
                InspectorUserId = inspector.Id,
                Notes = "فحص ميداني وفق خطوات ASTM D6433 بمنحنيات خصم تقريبية."
            };
            foreach (var line in result.Lines)
            {
                inspection.Distresses.Add(new Distress
                {
                    Code = line.Code,
                    Severity = line.Severity,
                    Quantity = (decimal)line.Quantity,
                    Unit = line.Unit,
                    Density = (decimal)line.Density,
                    DeductValue = (decimal)line.Deduct
                });
            }
            db.Inspections.Add(inspection);
            return inspection;
        }

        Inspect("DEMO-01", "S1", 225, today.AddDays(-6), (1, "M", 14), (10, "L", 18), (19, "L", 10));
        Inspect("DEMO-01", "S2", 225, today.AddDays(-5), (1, "L", 8), (13, "M", 2), (11, "L", 6));
        Inspect("DEMO-02", "S1", 225, today.AddDays(-3), (19, "L", 12), (10, "L", 6));
        Inspect("R-0001", "S1", 225, today.AddDays(-40), (19, "L", 6));
        Inspect("R-0003", "S1", 225, today.AddDays(-12), (1, "M", 18), (15, "M", 12), (10, "M", 16));
        Inspect("R-0005", "S1", 225, today.AddDays(-9), (1, "H", 28), (13, "H", 4), (15, "H", 20));
        Inspect("R-0005", "S2", 225, today.AddDays(-8), (1, "H", 22), (10, "H", 18));
        Inspect("INT-02", "S1", 225, today.AddDays(-2), (10, "L", 10), (19, "M", 8));
        Inspect("Z-01", "S1", 225, today.AddDays(-20), (19, "L", 15), (11, "L", 4));
        Inspect("LS-02", "S1", 225, today.AddDays(-1), (19, "L", 5));
        db.SaveChanges();

        foreach (var code in new[] { "DEMO-01", "DEMO-02", "R-0001", "R-0003", "R-0005", "INT-02", "Z-01", "LS-02" })
        {
            var element = by[code];
            var inspections = db.Inspections.Local.Where(i => i.ElementId == element.Id).ToList();
            var latest = inspections.GroupBy(i => i.SampleCode).Select(g => g.OrderByDescending(i => i.InspectedAt).First()).ToList();
            var pci = PciMath.Weighted(latest.Select(i => (i.Pci, i.SampleAreaM2)));
            element.LastInspectionAt = latest.Max(i => i.InspectedAt);
            ElementCondition.ApplyMeasurement(element, pci, null, null);
        }

        var history = new Dictionary<string, (TreatKind Treat, int Days, string Contract)>
        {
            ["DEMO-01"] = (TreatKind.CrackSeal, 87, "OS121"),
            ["DEMO-02"] = (TreatKind.ThinOverlay, 40, "C-2026-02"),
            ["R-0001"] = (TreatKind.MillOverlay, 520, "C-2024-11"),
            ["R-0003"] = (TreatKind.Patching, 210, ""),
            ["R-0006"] = (TreatKind.CrackSeal, 18, "C-2026-01"),
            ["R-0014"] = (TreatKind.Reconstruction, 1500, ""),
            ["LS-05"] = (TreatKind.Preventive, 70, "")
        };
        foreach (var pair in history)
        {
            by[pair.Key].LastTreatment = pair.Value.Treat;
            by[pair.Key].LastTreatmentAt = today.AddDays(-pair.Value.Days);
            by[pair.Key].LastContractRef = pair.Value.Contract;
        }

        var c1 = new Contract { Number = "C-2026-01", Title = "صيانة طرق الجنوب والغرب", Contractor = "شركة طرق نجد", StartDate = today.AddMonths(-8), EndDate = today.AddDays(200), Value = 4500000 };
        var c2 = new Contract { Number = "C-2026-02", Title = "الصيانة الوقائية والطبقات السطحية", Contractor = "شركة سفلت الرياض", StartDate = today.AddMonths(-4), EndDate = today.AddDays(18), Value = 1800000 };
        var c3 = new Contract { Number = "C-2025-09", Title = "إنارة وتجهيزات التقاطعات", Contractor = "مؤسسة أضواء المدينة", StartDate = today.AddMonths(-14), EndDate = today.AddDays(-12), Value = 900000 };
        var c4 = new Contract { Number = "C-2026-04", Title = "كشط وإعادة سفلتة المحاور", Contractor = "شركة المحاور الحديثة", StartDate = today.AddMonths(-2), EndDate = today.AddDays(400), Value = 6200000 };
        db.Contracts.AddRange(c1, c2, c3, c4);
        db.SaveChanges();

        db.Assignments.AddRange(
            new Assignment { ContractId = c1.Id, ElementId = by["DEMO-01"].Id, StartDate = c1.StartDate, EndDate = c1.EndDate, Notes = "تعميد المقطع التجريبي" },
            new Assignment { ContractId = c2.Id, ElementId = by["DEMO-02"].Id, StartDate = c2.StartDate, EndDate = today.AddDays(12), Notes = "ينتهي التعميد قريباً" },
            new Assignment { ContractId = c4.Id, ElementId = by["R-0005"].Id, StartDate = c4.StartDate, EndDate = c4.EndDate },
            new Assignment { ContractId = c3.Id, ElementId = by["INT-03"].Id, StartDate = c3.StartDate, EndDate = c3.EndDate, Notes = "انتهى مع العقد" },
            new Assignment { ContractId = c1.Id, ElementId = by["R-0007"].Id, StartDate = today.AddMonths(-2), EndDate = today.AddDays(160) });

        void Asset(string code, string element, AssetKind kind, string name, AssetState state, int? daysAgo, int interval)
        {
            db.Assets.Add(new RoadAsset
            {
                ElementId = by[element].Id,
                Kind = kind,
                Code = code,
                Name = name,
                Condition = state,
                LastInspectionAt = daysAgo is null ? null : today.AddDays(-daysAgo.Value),
                IntervalDays = interval
            });
        }
        Asset("AST-01", "INT-02", AssetKind.Lighting, "أعمدة إنارة التقاطع", AssetState.Good, 20, 180);
        Asset("AST-02", "INT-02", AssetKind.Sign, "لوحة إرشادية علوية", AssetState.Acceptable, 40, 180);
        Asset("AST-03", "INT-03", AssetKind.Lighting, "إنارة الدائري", AssetState.Poor, 200, 90);
        Asset("AST-04", "INT-03", AssetKind.Marking, "دهان مسارات التقاطع", AssetState.Failed, 220, 120);
        Asset("AST-05", "INT-05", AssetKind.Sign, "لوحات إرشادية", AssetState.Good, 15, 180);
        Asset("AST-06", "INT-01", AssetKind.Drainage, "مصائد مطر", AssetState.Acceptable, 30, 90);
        Asset("AST-07", "DEMO-01", AssetKind.Barrier, "حاجز معدني", AssetState.Good, 50, 365);
        Asset("AST-08", "R-0003", AssetKind.Drainage, "عبارات تصريف", AssetState.Poor, 160, 90);
        Asset("AST-09", "R-0005", AssetKind.Marking, "دهان محور الخرج", AssetState.Poor, null, 180);
        Asset("AST-10", "INT-04", AssetKind.Manhole, "أغطية غرف", AssetState.Acceptable, 300, 180);
        Asset("AST-11", "Z-01", AssetKind.Sidewalk, "أرصفة النرجس", AssetState.Good, 25, 365);
        Asset("AST-12", "LS-04", AssetKind.Lighting, "إنارة الشارع", AssetState.Failed, 400, 180);
        db.SaveChanges();

        var teams = db.Teams.ToList();
        int Team(string name) => teams.First(t => t.Name == name).Id;
        int ticketNo = 1;

        Complaint Ticket(string title, string element, TicketKind kind, TicketPriority priority, TicketStatus status, int ageDays, int sla, string team, int? respondedDaysAgo, int? closedDaysAgo)
        {
            var created = now.AddDays(-ageDays);
            var complaint = new Complaint
            {
                Number = $"BL-{today.Year}-{ticketNo++:000}",
                Title = title,
                ElementId = by[element].Id,
                Kind = kind,
                Priority = priority,
                Status = status,
                Description = title,
                ReporterName = "مواطن",
                ReporterPhone = "05xxxxxxxx",
                TeamId = Team(team),
                CreatedAt = created,
                SlaDays = sla,
                RespondedAt = respondedDaysAgo is null ? null : now.AddDays(-respondedDaysAgo.Value),
                ClosedAt = closedDaysAgo is null ? null : now.AddDays(-closedDaysAgo.Value)
            };
            db.Complaints.Add(complaint);
            return complaint;
        }

        var t1 = Ticket("حفر في المسار الأيمن", "DEMO-01", TicketKind.Pothole, TicketPriority.Critical, TicketStatus.New, 3, 1, "فريق الغرب", null, null);
        var t2 = Ticket("تجمع مياه عند المصرف", "DEMO-02", TicketKind.Drainage, TicketPriority.High, TicketStatus.InProgress, 8, 3, "فريق الغرب", 6, null);
        var t3 = Ticket("إنارة معطلة عند المخرج", "R-0003", TicketKind.Lighting, TicketPriority.Medium, TicketStatus.InProgress, 4, 7, "فريق الشرق", 1, null);
        var t4 = Ticket("حفرة أُغلقت ضمن المهلة", "R-0002", TicketKind.Pothole, TicketPriority.High, TicketStatus.Closed, 20, 3, "فريق الشرق", 19, 18);
        var t5 = Ticket("تشققات واسعة على المحور", "R-0005", TicketKind.Crack, TicketPriority.Critical, TicketStatus.InProgress, 2, 1, "فريق الجنوب", 1, null);
        var t6 = Ticket("بهتان دهان أرضي", "LS-02", TicketKind.Marking, TicketPriority.Low, TicketStatus.Closed, 40, 14, "فريق الشرق", 38, 30);
        var t7 = Ticket("هبوط عند غرفة التفتيش", "INT-03", TicketKind.Pothole, TicketPriority.High, TicketStatus.New, 1, 3, "فريق الشرق", null, null);
        db.SaveChanges();

        int orderNo = 1;
        WorkOrder Order(string element, OrderSource source, int? sourceId, TreatKind treat, string title, OrderStatus status, int contractId, string contractor, decimal planned, decimal executed, int progress, int age, int? dueIn, int? doneAgo)
        {
            var order = new WorkOrder
            {
                Number = $"WO-{today.Year}-{orderNo++:000}",
                Title = title,
                ElementId = by[element].Id,
                Source = source,
                SourceRefId = sourceId,
                Status = status,
                Treatment = treat,
                ContractId = contractId,
                Contractor = contractor,
                PlannedArea = planned,
                ExecutedArea = executed,
                ProgressPct = progress,
                CreatedAt = now.AddDays(-age),
                DueAt = dueIn is null ? null : today.AddDays(dueIn.Value),
                CompletedAt = doneAgo is null ? null : now.AddDays(-doneAgo.Value),
                CreatedByUserId = engineer.Id
            };
            db.WorkOrders.Add(order);
            return order;
        }

        var wo1 = Order("DEMO-01", OrderSource.Plan, null, TreatKind.CrackSeal, "إغلاق تشققات المقطع", OrderStatus.Completed, c1.Id, c1.Contractor, 1500, 1500, 100, 30, -20, 20);
        var wo2 = Order("DEMO-02", OrderSource.Complaint, t2.Id, TreatKind.Patching, "معالجة تجمع المياه والترقيع", OrderStatus.InProgress, c2.Id, c2.Contractor, 600, 200, 45, 6, -2, null);
        var wo3 = Order("R-0006", OrderSource.Preventive, null, TreatKind.Preventive, "صيانة وقائية دورية", OrderStatus.InProgress, c1.Id, c1.Contractor, 2000, 0, 20, 4, 12, null);
        var wo4 = Order("R-0014", OrderSource.Manual, null, TreatKind.Reconstruction, "إعادة إنشاء محور متدهور", OrderStatus.Draft, c4.Id, c4.Contractor, 4000, 0, 0, 2, 21, null);
        var wo5 = Order("R-0001", OrderSource.Plan, null, TreatKind.MillOverlay, "كشط وإعادة سفلتة", OrderStatus.Completed, c4.Id, c4.Contractor, 800, 800, 100, 40, -30, 30);
        var wo6 = Order("INT-03", OrderSource.Asset, null, TreatKind.Patching, "إصلاح إنارة ودهان التقاطع", OrderStatus.InProgress, c3.Id, c3.Contractor, 400, 0, 10, 9, 5, null);
        db.SaveChanges();
        t2.Status = TicketStatus.Converted;
        t2.WorkOrderId = wo2.Id;

        void Cost(WorkOrder order, CostKind kind, string desc, decimal qty, string unit, decimal unitCost)
        {
            db.CostLines.Add(new CostLine { WorkOrderId = order.Id, Kind = kind, Description = desc, Quantity = qty, Unit = unit, UnitCost = unitCost, Total = qty * unitCost });
        }
        Cost(wo1, CostKind.Labor, "فريق إغلاق الشقوق", 12, "يوم", 900);
        Cost(wo1, CostKind.Material, "مادة حشو ساخنة", 1.5m, "طن", 2800);
        Cost(wo2, CostKind.Labor, "طاقم الترقيع", 4, "يوم", 850);
        Cost(wo2, CostKind.Equipment, "قادوس ترقيع", 2, "يوم", 1400);
        Cost(wo5, CostKind.Material, "خلطة أسفلتية", 180, "طن", 220);
        Cost(wo5, CostKind.Equipment, "فرادة وقلاب", 6, "يوم", 3500);
        Cost(wo6, CostKind.Material, "مصابيح ولوحات", 8, "قطعة", 450);

        var plan = new AnnualPlan { Year = today.Year, Title = "خطة الصيانة السنوية " + today.Year, TotalBudget = 0 };
        db.Plans.Add(plan);
        db.SaveChanges();
        var budgetMap = new Dictionary<string, decimal>
        {
            ["نمار"] = 1400000, ["الحزم"] = 900000, ["العوالي"] = 800000, ["البطحاء"] = 1500000, ["الحائر"] = 1100000,
            ["الروضة"] = 2300000, ["السلي"] = 1300000, ["الشرق"] = 1800000, ["الشفا"] = 1600000, ["الشمال"] = 2400000
        };
        foreach (var pair in budgetMap)
            db.MunicipalityBudgets.Add(new MunicipalityBudget { PlanId = plan.Id, MunicipalityId = munis[pair.Key].Id, Amount = pair.Value });
        plan.TotalBudget = budgetMap.Values.Sum();

        PlanItem Item(string code, TreatKind treat, decimal area, decimal price, ItemStatus status, int creator, int? approver, int? orderId)
        {
            var element = by[code];
            var item = new PlanItem
            {
                PlanId = plan.Id,
                ElementId = element.Id,
                Treatment = treat,
                AreaM2 = area,
                UnitPrice = price,
                Cost = area * price,
                ConditionAtPlan = element.Udi,
                Priority = element.Udi is null ? 0 : TreatMatrix.Priority(element.Udi.Value, element.Class, element.AreaM2),
                Status = status,
                CreatedByUserId = creator,
                ApprovedByUserId = approver,
                CreatedAt = now.AddDays(-15),
                WorkOrderId = orderId
            };
            db.PlanItems.Add(item);
            return item;
        }
        var item1 = Item("DEMO-01", TreatKind.CrackSeal, 1500, 12, ItemStatus.Executed, engineer.Id, manager.Id, wo1.Id);
        var item2 = Item("R-0001", TreatKind.MillOverlay, 800, 65, ItemStatus.Executed, engineer.Id, manager.Id, wo5.Id);
        Item("R-0005", TreatKind.MillOverlay, 1200, 65, ItemStatus.Approved, engineer.Id, manager.Id, null);
        Item("R-0003", TreatKind.ThinOverlay, 2000, 28, ItemStatus.Proposed, engineer.Id, null, null);
        Item("R-0014", TreatKind.Reconstruction, 900, 190, ItemStatus.Proposed, manager.Id, null, null);
        wo1.Source = OrderSource.Plan;
        wo5.Source = OrderSource.Plan;

        var sch1 = new PreventiveSchedule { ElementId = by["R-0008"].Id, Title = "إغلاق تشققات دوري — الحزم", Treatment = TreatKind.CrackSeal, IntervalMonths = 4, LastDone = today.AddDays(-130), NextDue = today.AddDays(-5), IsActive = true };
        var sch2 = new PreventiveSchedule { ElementId = by["R-0010"].Id, Title = "طبقة وقائية — نمار", Treatment = TreatKind.Preventive, IntervalMonths = 12, LastDone = today.AddMonths(-11), NextDue = today.AddDays(20), IsActive = true };
        var sch3 = new PreventiveSchedule { ElementId = by["Z-05"].Id, Title = "صيانة شوارع الروضة", Treatment = TreatKind.Preventive, IntervalMonths = 6, LastDone = today.AddMonths(-4), NextDue = today.AddDays(70), IsActive = true };
        var sch4 = new PreventiveSchedule { ElementId = by["LS-05"].Id, Title = "صيانة شارع 15", Treatment = TreatKind.CrackSeal, IntervalMonths = 3, LastDone = today.AddDays(-95), NextDue = today.AddDays(-1), IsActive = true };
        db.Schedules.AddRange(sch1, sch2, sch3, sch4);
        db.SaveChanges();
        wo3.SourceRefId = sch2.Id;
        wo1.SourceRefId = item1.Id;
        wo5.SourceRefId = item2.Id;

        SurveyBatch Batch(string number, string title, string agency, string device, int calibDays, int surveyDays, BatchStatus status, string note)
        {
            return new SurveyBatch
            {
                Number = number,
                Title = title,
                Agency = agency,
                DeviceName = device,
                CalibrationDate = today.AddDays(-calibDays),
                SurveyDate = today.AddDays(-surveyDays),
                ImportedByUserId = engineer.Id,
                ImportedAt = now.AddDays(-surveyDays),
                Status = status,
                DecisionNote = note,
                ApprovedByUserId = status is BatchStatus.Accepted or BatchStatus.Rejected ? manager.Id : null,
                DecidedAt = status is BatchStatus.Accepted or BatchStatus.Rejected ? now.AddDays(-surveyDays + 1) : null
            };
        }

        var b1 = Batch("SB-001", "مسح آلي — المقاطع الرئيسية", "الإدارة العامة للمسح", "LCMS-2", 60, 15, BatchStatus.Accepted, "اعتُمدت القراءات السليمة بعد بوابة الجودة.");
        var b2 = Batch("SB-002", "مسح بأخطاء في بوابة الجودة", "جهة مسح تجريبية", "RSP-3", 30, 2, BatchStatus.InReview, "");
        var b3 = Batch("SB-003", "مسح مرفوض — معايرة منتهية", "جهة مسح تجريبية", "FWD-1", 400, 25, BatchStatus.Rejected, "رُفضت الدفعة لانتهاء معايرة الجهاز، واعتمد الرفض شخص غير المستورد.");
        db.Batches.AddRange(b1, b2, b3);
        db.SaveChanges();

        void Read(SurveyBatch batch, string code, decimal? iri, decimal? crack, decimal? rut, decimal? defl, decimal? fric)
        {
            bool exists = by.ContainsKey(code);
            bool duplicate = db.Readings.Local.Any(r => r.BatchId == batch.Id && r.ElementCode == code);
            bool stale = batch.CalibrationDate is null || batch.CalibrationDate.Value.Date < today.AddYears(-1);
            var findings = SurveyRules.Evaluate(code, exists, duplicate, iri, crack, rut, defl, fric, stale);
            db.Readings.Add(new SurveyReading
            {
                BatchId = batch.Id,
                ElementId = exists ? by[code].Id : null,
                ElementCode = code,
                Iri = iri,
                CrackingPct = crack,
                RutMm = rut,
                DeflectionMm = defl,
                Friction = fric,
                IsValid = findings.All(f => !f.IsError),
                Flags = string.Join("؛ ", findings.Select(f => (f.IsError ? "خطأ: " : "تنبيه: ") + f.Message))
            });
        }

        Read(b1, "R-0002", 1.8m, 6, 3, 0.40m, 58);
        Read(b1, "R-0004", 2.4m, 12, 6, 0.55m, 51);
        Read(b1, "R-0006", 1.6m, 4, 2, 0.32m, 64);
        Read(b1, "R-0011", 2.0m, 9, 4, 0.45m, 55);
        Read(b1, "INT-02", 2.2m, 11, 5, 0.50m, 49);
        Read(b1, "Z-02", 2.6m, 14, 7, 0.60m, 46);
        Read(b2, "R-0007", 2.5m, 10, 4, 0.50m, 50);
        Read(b2, "R-0008", 15m, 10, 4, 0.50m, 50);
        Read(b2, "UNKNOWN-9", 2m, 5, 3, 0.40m, 40);
        Read(b2, "R-0015", 9.5m, 5, 2, 0.30m, 60);
        Read(b3, "R-0013", 2.2m, 8, 4, 0.45m, 52);
        db.SaveChanges();

        foreach (var batch in new[] { b1, b2, b3 })
        {
            var readings = db.Readings.Local.Where(r => r.BatchId == batch.Id).ToList();
            batch.ReadingCount = readings.Count;
            batch.ErrorCount = readings.Count(r => !r.IsValid);
            batch.WarningCount = readings.Count(r => r.IsValid && r.Flags.Length > 0);
            if (batch.Status == BatchStatus.InReview && batch.ErrorCount == 0) batch.Status = BatchStatus.Verified;
        }

        foreach (var reading in db.Readings.Local.Where(r => r.BatchId == b1.Id && r.IsValid && r.ElementId != null))
        {
            var element = by[reading.ElementCode];
            var result = PcrMath.Compute((double)reading.Iri!.Value, (double)reading.CrackingPct!.Value, (double)reading.RutMm!.Value, (double)reading.DeflectionMm!.Value, (double)reading.Friction!.Value);
            element.LastSurveyAt = b1.SurveyDate;
            ElementCondition.ApplyMeasurement(element, null, (decimal)result.Pcr, (decimal)result.Safety);
            db.PcrSnapshots.Add(new PcrSnapshot
            {
                ElementId = element.Id,
                ReadingId = reading.Id,
                ComputedAt = b1.DecidedAt ?? now,
                Ride = (decimal)result.Ride,
                Crack = (decimal)result.Crack,
                Rut = (decimal)result.Rut,
                Structural = (decimal)result.Structural,
                Pcr = (decimal)result.Pcr,
                Safety = (decimal)result.Safety,
                Interpretation = result.Interpretation
            });
        }

        db.Activities.AddRange(
            new ActivityEntry { UserId = admin.Id, UserName = admin.FullName, Action = "تهيئة", Entity = "النظام", EntityId = "seed", Details = "تحميل البيانات التجريبية للشبكة", At = now.AddMinutes(-30) },
            new ActivityEntry { UserId = inspector.Id, UserName = inspector.FullName, Action = "فحص", Entity = "عنصر", EntityId = "DEMO-01", Details = "تسجيل فحصين ميدانيين وحساب PCI", At = now.AddDays(-5) },
            new ActivityEntry { UserId = engineer.Id, UserName = engineer.FullName, Action = "استيراد", Entity = "دفعة مسح", EntityId = "SB-001", Details = "استيراد قراءات المسح الآلي", At = now.AddDays(-15) },
            new ActivityEntry { UserId = manager.Id, UserName = manager.FullName, Action = "اعتماد", Entity = "دفعة مسح", EntityId = "SB-001", Details = "اعتماد الدفعة بعد فصل المهام", At = now.AddDays(-14) });
        db.SaveChanges();
    }

    private const string NetworkRows = """
DEMO-01;S;B;نمار;طويق;مقطع طريق للتجربة 1;بداية تجريبية;نهاية تجريبية;1.3;14;0;4;65
DEMO-02;S;C;نمار;طويق;مقطع طريق للتجربة 2;بداية المقطع;نهاية المقطع;0.8;12;0;3;82
R-0001;S;A;البطحاء;البطحاء;طريق الملك فهد — مقطع البطحاء;تقاطع العليا;الدائري;2.4;18;0;4;88
R-0002;S;A;الروضة;الروضة;طريق الملك عبدالله — مقطع الروضة;تقاطع التخصصي;الدائري الشرقي;3.1;20;0;4;76
R-0003;S;B;الشرق;النسيم;طريق الدائري الشرقي — مقطع 1;مخرج النسيم;مخرج الروابي;4.2;16;0;4;58
R-0004;S;B;السلي;السلي;طريق الدمام — مقطع السلي;بداية السلي;نهاية السلي;2.2;15;0;3;71
R-0005;S;C;الحائر;الحائر;طريق الخرج — مقطع الحائر;مدخل الحائر;مخرج الحائر;3.6;12;0;2;47
R-0006;S;A;الشمال;النرجس;طريق الملك سلمان — مقطع النرجس;تقاطع الثمامة;مدخل النرجس;2.8;18;0;4;91
R-0007;S;B;الشفا;الشفا;طريق ديراب — مقطع الشفا;مدخل الشفا;نهاية الشفا;1.9;11;0;2;63
R-0008;S;D;الحزم;الحزم;شارع الحزم الرئيسي;بداية الحي;نهاية الحي;1.1;10;0;2;54
R-0009;S;C;العوالي;العوالي;طريق العوالي;مدخل العوالي;تقاطع الجنوب;1.6;12;0;2;69
R-0010;S;B;نمار;نمار;طريق نمار;مدخل نمار;وادي نمار;1.4;11;0;2;78
R-0011;S;A;الروضة;الريان;طريق التخصصي — مقطع الريان;شمال الريان;جنوب الريان;1.7;14;0;3;84
R-0012;S;C;الشرق;الروابي;طريق خريص الفرعي;مخرج 12;مخرج 15;2.0;12;0;2;-
R-0013;S;B;الشمال;الياسمين;شارع أنس بن مالك;مدخل الياسمين;الدائري الشمالي;1.5;14;0;3;73
R-0014;S;D;الحائر;الحائر;طريق الحائر القديم;وسط الحائر;الطرف الجنوبي;2.5;9;0;2;41
R-0015;S;A;البطحاء;الديرة;طريق البطحاء;بداية البطحاء;نهاية البطحاء;1.2;16;0;3;86
R-0016;S;C;السلي;السلي;محور السلي الجنوبي;تقاطع 1;تقاطع 4;1.8;12;0;2;60
INT-01;I;B;نمار;طويق;تقاطع طريق التجربة;-;-;0;0;4200;4;74
INT-02;I;A;الروضة;الروضة;تقاطع الملك فهد مع الملك عبدالله;-;-;0;0;8600;6;81
INT-03;I;B;الشرق;النسيم;تقاطع الدائري الشرقي مع طريق الدمام;-;-;0;0;6400;4;52
INT-04;I;C;الحائر;الحائر;تقاطع الخرج مع طريق الحائر;-;-;0;0;3100;4;44
INT-05;I;A;الشمال;النرجس;تقاطع الملك سلمان مع الثمامة;-;-;0;0;7200;6;90
INT-06;I;B;الشفا;الشفا;تقاطع ديراب;-;-;0;0;2800;4;66
INT-07;I;C;الحزم;الحزم;تقاطع الحزم;-;-;0;0;1900;3;-
INT-08;I;D;العوالي;العوالي;تقاطع العوالي المحلي;-;-;0;0;1500;2;-
Z-01;G;C;الشمال;النرجس;حي النرجس — شبكة داخلية;-;-;6.5;8;52000;2;80
Z-02;G;C;الشمال;الياسمين;حي الياسمين — شبكة داخلية;-;-;5.2;8;41000;2;77
Z-03;G;D;الشفا;الشفا;حي الشفا — شوارع داخلية;-;-;4.4;7;28000;2;61
Z-04;G;D;الحزم;الحزم;حي الحزم — شوارع داخلية;-;-;3.8;7;24000;2;49
Z-05;G;C;الروضة;الروضة;حي الروضة — شبكة داخلية;-;-;4.1;8;33000;2;72
Z-06;G;B;البطحاء;الديرة;حي الديرة — شوارع داخلية;-;-;2.2;7;15000;2;-
Z-07;G;C;السلي;السلي;حي السلي — شبكة داخلية;-;-;5.0;8;39000;2;57
Z-08;G;D;العوالي;العوالي;حي العوالي — شوارع داخلية;-;-;3.3;7;21000;2;64
LS-01;L;D;نمار;طويق;شارع 12 حي طويق;-;-;0.35;8;0;2;70
LS-02;L;D;الروضة;الريان;شارع الورود;-;-;0.42;9;0;2;88
LS-03;L;D;الشرق;النسيم;شارع 7 النسيم;-;-;0.28;8;0;2;63
LS-04;L;D;الحائر;الحائر;شارع المسجد;-;-;0.22;7;0;1;46
LS-05;L;D;الشمال;النرجس;شارع 15 النرجس;-;-;0.50;10;0;2;84
LS-06;L;D;الشفا;الشفا;شارع الوادي;-;-;0.31;8;0;2;59
LS-07;L;D;الحزم;الحزم;شارع المدرسة;-;-;0.26;7;0;1;-
LS-08;L;D;السلي;السلي;شارع السوق;-;-;0.38;9;0;2;67
LS-09;L;D;البطحاء;البطحاء;شارع السويلم;-;-;0.19;7;0;1;72
LS-10;L;D;العوالي;العوالي;شارع 3 العوالي;-;-;0.24;8;0;1;74
""";
}
