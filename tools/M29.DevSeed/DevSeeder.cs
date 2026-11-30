using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using M29.Contracts;

namespace M29.DevSeed;

public static class DevSeeder
{
    private const decimal HourlyRate = 650m;
    private const decimal MaxHoursPerEntry = 8m;

    private static readonly string[] Activities = ["Skräddarsyning", "Snickeri", "Grafisk design", "Webbutveckling", "Montering", "Transport"];

    public static bool IsLocal(Uri address) => address.IsLoopback;

    public static async Task RunAsync(HttpClient client, LoginRequest admin, DateOnly today)
    {
        if (client.BaseAddress is not { } address || !IsLocal(address))
        {
            throw new InvalidOperationException($"Refusing to seed {client.BaseAddress}: only a local API (localhost) may be seeded.");
        }

        var login = await SendAsync<LoginResponse>(client, HttpMethod.Post, "api/auth/login", admin);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        if ((await SendAsync<List<CustomerDto>>(client, HttpMethod.Get, "api/customers")).Count > 0)
        {
            throw new InvalidOperationException("Refusing to seed: the database already has customers. Seed only an empty database.");
        }

        var seed = new Seed(client, today);
        await seed.RunAsync(login.User, admin.Password);
    }

    private sealed class Seed(HttpClient client, DateOnly today)
    {
        private readonly List<UserDto> _workers = [];
        private int _timeSlot;

        public async Task RunAsync(UserDto admin, string password)
        {
            _workers.Add(admin);
            _workers.Add(await UserAsync("erik", "Erik Åström", password));
            _workers.Add(await UserAsync("sara", "Sara Lindqvist", password));
            _workers.Add(await UserAsync("jonas", "Jonas Öberg", password));
            var erik = _workers[1];
            var sara = _workers[2];
            var jonas = _workers[3];

            await ActivitiesAsync();
            var skraddarsyning = await CategoryAsync("Skräddarsyning");
            var snickeri = await CategoryAsync("Snickeri");
            var design = await CategoryAsync("Grafisk design");
            var webb = await CategoryAsync("Webb");

            var kostym = await CustomerAsync("Åkessons Kostym AB", "556123-4567", "Per Åkesson", "per@akessonskostym.se", "070-123 45 67", "Ängsvägen 4, 224 56 Lund");
            var hotell = await CustomerAsync("Älvstranden Hotell AB", "556987-6543", "Maria Ek", "maria.ek@alvstrandenhotell.se", "031-55 44 33", "Kajgatan 12, 417 64 Göteborg");
            var cafe = await CustomerAsync("Öbergs Café & Bageri", null, "Göran Öberg", "goran@obergscafe.se", "072-987 65 43", "Björkgränd 7, 752 31 Uppsala");
            var brf = await CustomerAsync("Brf Ängsgården", "769612-3456", "Lena Sjöström", "styrelsen@angsgarden.se", null, "Ängsgårdsvägen 20, 123 45 Farsta");
            var tandvard = await CustomerAsync("Tandvården i Höör", "556444-1122", "Åsa Nyström", "info@tandvardenhoor.se", "0413-200 10", "Storgatan 3, 243 30 Höör");

            var columns = (await GetAsync<List<ColumnDto>>("api/columns")).OrderBy(c => c.Position).ToList();
            ColumnDto Column(int index) => columns[Math.Min(index, columns.Count - 1)];

            var kostymer = await JobAsync(kostym, "Måttsydda kostymer till personalen", "Sex kostymer i ylle, med måttagning och två provningar.", skraddarsyning, erik, 14, 45, Column(0));
            await OfferAsync(kostymer, [Labour("Måttagning och mönster", 32), Material("Ylletyg", 1, 18_500, 15), Material("Foder och knappar", 1, 2_400, 20)], "Utkast efter måttagning.", []);
            await JobAsync(brf, "Logotyp och webbplats", "Föreningen vill ha pris på en ny logotyp och en enkel hemsida.", design, null, null, null, Column(0));

            var meny = await JobAsync(cafe, "Menygrafik och skyltar", "Layout av meny och affischer samt tryck.", design, sara, 7, 30, Column(1));
            var tryck = await SupplierQuoteAsync(meny, "Tryckeriet i Uppsala", 8_280m, today.AddDays(20), "Offert tryck av menyer, 8 omgångar.");
            await SupplierQuoteAsync(meny, "Skylt & Ljus AB", 5_400m, today.AddDays(-5), "Ljuslåda inklusive frakt, utgången.");
            await OfferAsync(meny, [Labour("Layout och original", 24), Labour("Korrektur och tryckfiler", 30), Material("Tryck av menyer", 8, 1_150, 15) with { SupplierQuoteId = tryck.Id }, Material("Ljuslåda till skylt", 1, 6_000, 10)], "Pris gäller i 30 dagar.", [OfferStatus.Sent]);

            var disk = await JobAsync(tandvard, "Ny receptionsdisk", "Ny disk i ek till väntrummet, med plats för skärm.", snickeri, jonas, 21, 60, Column(1));
            var first = await OfferAsync(disk, [Labour("Snickeri disk", 40), Material("Ek-laminat och skivor", 1, 14_000, 20)], "Första förslaget.", [OfferStatus.Sent, OfferStatus.Rejected]);
            await OfferAsync(disk, [Labour("Snickeri disk", 32), Material("Björklaminat och skivor", 1, 9_800, 20)], "Billigare material efter samtal med Åsa.", [OfferStatus.Sent], first);

            var gardiner = await JobAsync(hotell, "Gardiner och stoppning till lobbyn", "Måttsydda gardiner och omklädda fåtöljer i hotellobbyn.", skraddarsyning, erik, -3, 40, Column(2));
            await OfferAsync(gardiner, [Labour("Måttagning och mönster", 12), Labour("Sömnad och montering", 48), Material("Gardintyg", 1, 42_000, 15), Material("Stoppning och klädsel", 1, 8_900, 15)], null, [OfferStatus.Sent, OfferStatus.Approved]);
            await TimeAsync(gardiner, 12);
            await LinkAsync(gardiner, "https://example.com/inspiration", "Inspirationsbilder från kunden");

            var hotellwebb = await JobAsync(hotell, "Ny webbplats med bokning", "Responsiv webbplats med bokningsmodul och två språk.", webb, sara, -25, -2, Column(3));
            await OfferAsync(hotellwebb, [Labour("Design och prototyp", 16), Labour("Utveckling", 24), Material("Bokningsmodul, licens", 1, 11_200, 15), Material("Domän och webbhotell, första året", 1, 3_800, 15)], null, [OfferStatus.Sent, OfferStatus.Approved]);
            await TimeAsync(hotellwebb, 34);
            await ExtraWorkAsync(hotellwebb, "Extra språkversion på engelska", 3, 4_200, ExtraWorkStatus.Proposed);
            await ClaimAsync(hotellwebb, "Bokningsformuläret tappade telefonnummer", "Fältet sparades inte efter en uppdatering av modulen.", "Rättat och publicerat.", 650);
            await StatusAsync(hotellwebb, -20, "Design och prototyp är godkända. Bokningsmodulen kräver mer anpassning än väntat.");
            await StatusAsync(hotellwebb, -10, "Sidorna är byggda och texterna inlagda.");
            await StatusAsync(hotellwebb, -3, "Bokningen testas, resten är klart.");
            await LinkAsync(hotellwebb, "https://www.w3.org/WAI/standards-guidelines/wcag/", "Riktlinjer för tillgänglighet (WCAG)");

            var uniformer = await JobAsync(kostym, "Uniformer till butikspersonal", "Sex uniformer i bomullstwill.", skraddarsyning, jonas, -30, -5, Column(3));
            await OfferAsync(uniformer, [Labour("Ommätning och mönster", 6), Labour("Sömnad", 14), Material("Bomullstwill", 1, 9_500, 15)], null, [OfferStatus.Sent, OfferStatus.Approved]);
            await ExtraWorkAsync(uniformer, "Extra provning för två personer", 4, 5_600, ExtraWorkStatus.Approved);
            await ExtraWorkAsync(uniformer, "Broderad logotyp på ärmen", 2, 2_900, ExtraWorkStatus.Declined);
            await TimeAsync(uniformer, 27);
            await StatusAsync(uniformer, -12, "Tyget är klippt. Två personer behöver en extra provning, som läggs som ÄTA.");

            var bakdisk = await JobAsync(cafe, "Bakdisk i björk", "Platsbyggd bakdisk med hyllor i björkfaner.", snickeri, erik, -40, -8, Column(4));
            await OfferAsync(bakdisk, [Labour("Snickeri", 16), Material("Björkfaner och lack", 1, 4_600, 20)], null, [OfferStatus.Sent, OfferStatus.Approved]);
            await TimeAsync(bakdisk, 15.5m);
            await ClaimAsync(bakdisk, "Hyllplan böjer sig", "För tunt material på de bredaste facken.", null, 0);

            var tavla = await JobAsync(brf, "Anslagstavla i ek", "Ny anslagstavla med låsbart glasskåp i porten.", snickeri, sara, -60, -45, Column(5));
            await OfferAsync(tavla, [Labour("Montering", 8), Material("Glasskåp i ek", 1, 16_500, 15)], null, [OfferStatus.Sent, OfferStatus.Approved]);
            await TimeAsync(tavla, 6);
        }

        private async Task<UserDto> UserAsync(string username, string name, string password)
        {
            var existing = (await GetAsync<List<UserDto>>("api/users")).FirstOrDefault(u => u.Username == username);
            return existing ?? await PostAsync<UserDto>("api/users", new CreateUserRequest(username, name, password, Roles.Employee));
        }

        private async Task ActivitiesAsync()
        {
            var existing = (await GetAsync<List<ActivityDto>>("api/activities")).Select(a => a.Name).ToHashSet();
            foreach (var name in Activities.Where(a => !existing.Contains(a))) await PostAsync<ActivityDto>("api/activities", new SaveNameRequest(name));
        }

        private async Task<int> CategoryAsync(string name)
        {
            var existing = (await GetAsync<List<CategoryDto>>("api/categories")).FirstOrDefault(c => c.Name == name);
            return (existing ?? await PostAsync<CategoryDto>("api/categories", new SaveNameRequest(name))).Id;
        }

        private Task<CustomerDto> CustomerAsync(string name, string? orgNo, string contact, string email, string? phone, string address) =>
            PostAsync<CustomerDto>("api/customers", new SaveCustomerRequest(name, orgNo, contact, email, phone, address));

        private async Task<JobDto> JobAsync(CustomerDto customer, string title, string description, int category, UserDto? responsible, int? startDays, int? deliveryDays, ColumnDto column)
        {
            var job = await PostAsync<JobDto>("api/jobs", new SaveJobRequest(customer.Id, title, description, category, responsible?.Id,
                startDays is { } start ? today.AddDays(start) : null, deliveryDays is { } delivery ? today.AddDays(delivery) : null));
            return job.ColumnId == column.Id ? job : await PostAsync<JobDto>($"api/jobs/{job.Id}/move", new MoveJobRequest(column.Id, int.MaxValue, job.Version));
        }

        private Task<SupplierQuoteDto> SupplierQuoteAsync(JobDto job, string supplier, decimal amount, DateOnly validUntil, string note) =>
            PostAsync<SupplierQuoteDto>($"api/jobs/{job.Id}/supplier-quotes", new SaveSupplierQuoteRequest(supplier, amount, validUntil, null, note));

        private async Task<OfferDto> OfferAsync(JobDto job, IReadOnlyList<SaveOfferRowRequest> rows, string? note, string[] statuses, OfferDto? copyFrom = null)
        {
            var offer = await PostAsync<OfferDto>($"api/jobs/{job.Id}/offers", new CreateOfferRequest(copyFrom?.Id));
            offer = await SendAsync<OfferDto>(client, HttpMethod.Put, $"api/offers/{offer.Id}", new UpdateOfferRequest(note, rows, offer.Version));
            foreach (var status in statuses)
            {
                offer = await PostAsync<OfferDto>($"api/offers/{offer.Id}/status", new SetOfferStatusRequest(status, offer.Version));
            }

            return offer;
        }

        private static SaveOfferRowRequest Labour(string description, decimal hours) => new(OfferRowKind.Labour, description, hours, HourlyRate, 0);

        private static SaveOfferRowRequest Material(string description, decimal quantity, decimal purchasePrice, decimal markupPercent) =>
            new(OfferRowKind.Material, description, quantity, purchasePrice, markupPercent);

        // Each entry gets its own person and weekday, so no one passes the API's 24 hours per day.
        private async Task TimeAsync(JobDto job, decimal hours)
        {
            for (var left = hours; left > 0; left -= MaxHoursPerEntry)
            {
                var worker = _workers[_timeSlot % _workers.Count];
                var date = WorkdayBefore(_timeSlot / _workers.Count);
                var activity = Activities[_timeSlot % Activities.Length];
                _timeSlot++;
                await PostAsync<TimeEntryDto>("api/time-entries", new SaveTimeEntryRequest(worker.Id, job.Id, date, Math.Min(left, MaxHoursPerEntry), activity, null));
            }
        }

        private DateOnly WorkdayBefore(int workdaysBack)
        {
            var date = today;
            for (var i = 0; i <= workdaysBack; i++)
            {
                do date = date.AddDays(-1);
                while (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday);
            }

            return date;
        }

        private async Task ExtraWorkAsync(JobDto job, string description, decimal hours, decimal amount, string status)
        {
            var extra = await PostAsync<ExtraWorkDto>($"api/jobs/{job.Id}/extra-works", new SaveExtraWorkRequest(description, hours, amount));
            if (status != ExtraWorkStatus.Proposed)
            {
                await PostAsync<ExtraWorkDto>($"api/extra-works/{extra.Id}/status", new SetExtraWorkStatusRequest(status, extra.Version));
            }
        }

        private Task ClaimAsync(JobDto job, string description, string cause, string? action, decimal cost) =>
            PostAsync<ClaimDto>($"api/jobs/{job.Id}/claims", new SaveClaimRequest(description, cause, action, cost));

        private Task StatusAsync(JobDto job, int days, string text) =>
            PostAsync<StatusEntryDto>($"api/jobs/{job.Id}/status-entries", new SaveStatusEntryRequest(today.AddDays(days), text));

        private Task LinkAsync(JobDto job, string url, string description) =>
            PostAsync<JobLinkDto>($"api/jobs/{job.Id}/links", new SaveJobLinkRequest(url, description));

        private Task<T> GetAsync<T>(string path) => SendAsync<T>(client, HttpMethod.Get, path);

        private Task<T> PostAsync<T>(string path, object body) => SendAsync<T>(client, HttpMethod.Post, path, body);
    }

    private static async Task<T> SendAsync<T>(HttpClient client, HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body, body.GetType()) };
        using var response = await client.SendAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            var detail = await response.Content.ReadAsStringAsync();
            throw new InvalidOperationException(response.StatusCode == HttpStatusCode.Unauthorized
                ? "Login failed. Check M29_DEV_USERNAME and M29_DEV_PASSWORD against Admin__Username and Admin__Password in deploy/.env."
                : $"{method} {path} failed with {(int)response.StatusCode}: {detail}");
        }

        return (await response.Content.ReadFromJsonAsync<T>())!;
    }
}
