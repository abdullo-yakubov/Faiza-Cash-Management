using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

public static partial class DistributionApi
{
    static readonly string[] Units = ["pcs", "kg", "l", "m", "pack"];
    static readonly string[] StorageConditions = ["dry", "chilled", "frozen"];

    static object ProductView(Product p) => new
    {
        p.Id, p.Sku, p.Name, p.Barcode, p.BrandId, brand = p.Brand?.Name, p.ManufacturerId, manufacturer = p.Manufacturer?.Name, p.CategoryId, category = p.Category?.Name,
        p.BaseUnit, p.StorageCondition, p.ShelfLifeDays, p.MinStock, p.WeightKg, p.TrackLots, p.ImageUrl, p.ImageSource, p.Active,
        packages = p.Packages.OrderBy(x => x.Factor).Select(x => new { x.Id, x.Unit, x.Name, x.Factor, x.Barcode }),
    };

    static async Task<Product> ApplyProduct(CashDb db, Product p, ProductInput x, CancellationToken ct)
    {
        p.Sku = Code(x.Sku, 40);
        p.Name = Name(x.Name, 200);
        p.Barcode = Optional(x.Barcode, 32);
        if (p.Barcode is not null && !System.Text.RegularExpressions.Regex.IsMatch(p.Barcode, "^[0-9]{8,14}$")) throw new BusinessException("Штрихкод: от 8 до 14 цифр.", 400);
        if (!Units.Contains(x.BaseUnit) || !StorageConditions.Contains(x.StorageCondition)) throw new BusinessException("Выберите единицу измерения и условия хранения.", 400);
        if (x.ShelfLifeDays is <= 0 or > 3650 || !Quantity.IsValidOrZero(x.MinStock) || !Quantity.IsValidOrZero(x.WeightKg)) throw new BusinessException("Проверьте срок годности, минимальный запас и вес.", 400);
        if (p.Id != 0 && p.BaseUnit != x.BaseUnit && await db.Set<StockBalance>().AnyAsync(b => b.ProductId == p.Id, ct))
            throw new BusinessException("Базовую единицу нельзя менять у товара с движениями.", 409);
        if (x.BrandId is { } brand && !await db.Set<Brand>().AnyAsync(b => b.Id == brand && b.Active, ct)) throw new BusinessException("Бренд не найден.", 400);
        if (x.ManufacturerId is { } maker && !await db.Set<Manufacturer>().AnyAsync(m => m.Id == maker && m.Active, ct)) throw new BusinessException("Производитель не найден.", 400);
        if (x.CategoryId is { } category && !await db.Set<ProductCategory>().AnyAsync(c => c.Id == category && c.Active, ct)) throw new BusinessException("Категория не найдена.", 400);
        var image = Optional(x.ImageUrl, 500);
        if (image is not null && !(Uri.TryCreate(image, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)) throw new BusinessException("Ссылка на изображение должна начинаться с https://.", 400);
        // Публичное изображение без указания источника не сохраняется (соблюдение прав использования).
        var source = Optional(x.ImageSource, 500);
        if (image is not null && source is null) throw new BusinessException("Укажите источник изображения.", 400);
        (p.BrandId, p.ManufacturerId, p.CategoryId, p.BaseUnit, p.StorageCondition, p.ShelfLifeDays, p.MinStock, p.WeightKg, p.TrackLots, p.ImageUrl, p.ImageSource) =
            (x.BrandId, x.ManufacturerId, x.CategoryId, x.BaseUnit, x.StorageCondition, x.ShelfLifeDays, x.MinStock, x.WeightKg, x.TrackLots, image, image is null ? null : source);
        if (x.Active is { } active) p.Active = active;
        return p;
    }

    static void MapCatalog(RouteGroupBuilder api)
    {
        api.MapGet("/manufacturers", async (CashDb db, CancellationToken ct) =>
            Results.Ok(await db.Set<Manufacturer>().AsNoTracking().OrderBy(x => x.Name).Select(x => new { x.Id, x.Name, x.Country, x.CounterpartyId, x.Active }).ToListAsync(ct)))
            .RequireAuthorization(p => p.RequireRole(CatalogReaders.Split(',')));
        api.MapPost("/manufacturers", async (ManufacturerInput x, CashDb db, Audit audit, HttpContext ctx) => await SaveManufacturer(null, x, db, audit, ctx))
            .RequireAuthorization(p => p.RequireRole(Writers.Split(',')));
        api.MapPut("/manufacturers/{id:long}", async (long id, ManufacturerInput x, CashDb db, Audit audit, HttpContext ctx) => await SaveManufacturer(id, x, db, audit, ctx))
            .RequireAuthorization(p => p.RequireRole(Writers.Split(',')));

        api.MapGet("/brands", async (CashDb db, CancellationToken ct) =>
            Results.Ok(await db.Set<Brand>().AsNoTracking().OrderBy(x => x.Name).Select(x => new { x.Id, x.Name, x.ManufacturerId, manufacturer = x.Manufacturer == null ? null : x.Manufacturer.Name, x.Active }).ToListAsync(ct)))
            .RequireAuthorization(p => p.RequireRole(CatalogReaders.Split(',')));
        api.MapPost("/brands", async (BrandInput x, CashDb db, Audit audit, HttpContext ctx) => await SaveBrand(null, x, db, audit, ctx))
            .RequireAuthorization(p => p.RequireRole(Writers.Split(',')));
        api.MapPut("/brands/{id:long}", async (long id, BrandInput x, CashDb db, Audit audit, HttpContext ctx) => await SaveBrand(id, x, db, audit, ctx))
            .RequireAuthorization(p => p.RequireRole(Writers.Split(',')));

        api.MapGet("/product-categories", async (CashDb db, CancellationToken ct) =>
            Results.Ok(await db.Set<ProductCategory>().AsNoTracking().OrderBy(x => x.Name).Select(x => new { x.Id, x.Name, x.ParentId, x.Active }).ToListAsync(ct)))
            .RequireAuthorization(p => p.RequireRole(CatalogReaders.Split(',')));
        api.MapPost("/product-categories", async (ProductCategoryInput x, CashDb db, Audit audit, HttpContext ctx) =>
        {
            var ct = ctx.RequestAborted;
            var name = Name(x.Name, 120);
            if (x.ParentId is { } parent && !await db.Set<ProductCategory>().AnyAsync(c => c.Id == parent, ct)) throw new BusinessException("Родительская категория не найдена.", 400);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await Lock(db, "dist-category:" + x.ParentId + ":" + name.ToUpperInvariant(), ct);
            if (await db.Set<ProductCategory>().AnyAsync(c => c.ParentId == x.ParentId && c.Name.ToUpper() == name.ToUpper(), ct)) throw new BusinessException("Такая категория уже существует.", 409);
            var row = new ProductCategory { Name = name, ParentId = x.ParentId, Active = x.Active ?? true };
            db.Set<ProductCategory>().Add(row);
            await db.SaveChangesAsync(ct);
            await audit.Add(ctx.UserId(), "dist_category_saved", "product_category", row.Id, new { row.Name, row.ParentId });
            await tx.CommitAsync(ct);
            return Results.Created($"/api/distribution/product-categories/{row.Id}", new { row.Id, row.Name, row.ParentId, row.Active });
        }).RequireAuthorization(p => p.RequireRole(Writers.Split(',')));

        api.MapGet("/products", async (string? q, long? brandId, long? categoryId, bool? active, CashDb db, CancellationToken ct) =>
        {
            if (q?.Length > 100 || q?.Contains('\0') == true) throw new BusinessException("Слишком длинный запрос.", 400);
            var query = db.Set<Product>().AsNoTracking().Include(p => p.Brand).Include(p => p.Manufacturer).Include(p => p.Category).Include(p => p.Packages).AsQueryable();
            if (!string.IsNullOrWhiteSpace(q)) { var t = q.Trim().ToUpper(); query = query.Where(p => p.Name.ToUpper().Contains(t) || p.Sku.Contains(t) || p.Barcode == q.Trim() || p.Packages.Any(x => x.Barcode == q.Trim())); }
            if (brandId.HasValue) query = query.Where(p => p.BrandId == brandId);
            if (categoryId.HasValue) query = query.Where(p => p.CategoryId == categoryId);
            if (active.HasValue) query = query.Where(p => p.Active == active);
            return Results.Ok((await query.OrderBy(p => p.Name).Take(500).ToListAsync(ct)).Select(ProductView));
        }).RequireAuthorization(p => p.RequireRole(CatalogReaders.Split(',')));
        api.MapGet("/products/{id:long}", async (long id, CashDb db, CancellationToken ct) =>
            await db.Set<Product>().AsNoTracking().Include(p => p.Brand).Include(p => p.Manufacturer).Include(p => p.Category).Include(p => p.Packages).SingleOrDefaultAsync(p => p.Id == id, ct) is { } p
                ? Results.Ok(ProductView(p)) : Results.NotFound())
            .RequireAuthorization(p => p.RequireRole(CatalogReaders.Split(',')));
        api.MapPost("/products", async (ProductInput x, CashDb db, Audit audit, HttpContext ctx) =>
        {
            var ct = ctx.RequestAborted;
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var product = await ApplyProduct(db, new Product(), x, ct);
            await Lock(db, "dist-sku:" + product.Sku, ct);
            if (await db.Set<Product>().AnyAsync(p => p.Sku == product.Sku, ct)) throw new BusinessException("Товар с таким артикулом уже существует.", 409);
            db.Set<Product>().Add(product);
            await db.SaveChangesAsync(ct);
            await audit.Add(ctx.UserId(), "dist_product_saved", "product", product.Id, new { product.Sku, product.Name, product.BaseUnit, product.StorageCondition });
            await tx.CommitAsync(ct);
            return Results.Created($"/api/distribution/products/{product.Id}", ProductView(product));
        }).RequireAuthorization(p => p.RequireRole(Writers.Split(',')));
        api.MapPut("/products/{id:long}", async (long id, ProductInput x, CashDb db, Audit audit, HttpContext ctx) =>
        {
            var ct = ctx.RequestAborted;
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var product = await db.Set<Product>().FromSqlInterpolated($"""SELECT * FROM "DistProducts" WHERE "Id" = {id} FOR UPDATE""").Include(p => p.Packages).SingleOrDefaultAsync(ct);
            if (product is null) return Results.NotFound();
            await ApplyProduct(db, product, x, ct);
            if (await db.Set<Product>().AnyAsync(p => p.Id != id && p.Sku == product.Sku, ct)) throw new BusinessException("Товар с таким артикулом уже существует.", 409);
            await db.SaveChangesAsync(ct);
            await audit.Add(ctx.UserId(), "dist_product_saved", "product", product.Id, new { product.Sku, product.Name, product.Active });
            await tx.CommitAsync(ct);
            return Results.Ok(ProductView(product));
        }).RequireAuthorization(p => p.RequireRole(Writers.Split(',')));
        api.MapPost("/products/{id:long}/packages", async (long id, ProductPackageInput x, CashDb db, Audit audit, HttpContext ctx) =>
        {
            var ct = ctx.RequestAborted;
            var unit = x.Unit?.Trim().ToLowerInvariant() ?? "";
            if (!System.Text.RegularExpressions.Regex.IsMatch(unit, "^[a-z0-9_-]{1,12}$")) throw new BusinessException("Код упаковки: латиница и цифры, до 12 символов.", 400);
            if (!Quantity.IsValid(x.Factor) || x.Factor == 1m) throw new BusinessException("Коэффициент упаковки должен быть больше нуля и не равен единице.", 400);
            var barcode = Optional(x.Barcode, 32);
            if (barcode is not null && !System.Text.RegularExpressions.Regex.IsMatch(barcode, "^[0-9]{8,14}$")) throw new BusinessException("Штрихкод: от 8 до 14 цифр.", 400);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var product = await db.Set<Product>().FromSqlInterpolated($"""SELECT * FROM "DistProducts" WHERE "Id" = {id} FOR UPDATE""").SingleOrDefaultAsync(ct);
            if (product is null) return Results.NotFound();
            if (unit == product.BaseUnit || await db.Set<ProductPackage>().AnyAsync(p => p.ProductId == id && p.Unit == unit, ct)) throw new BusinessException("Такая упаковка уже есть у товара.", 409);
            var row = new ProductPackage { ProductId = id, Unit = unit, Name = Name(x.Name, 60), Factor = x.Factor, Barcode = barcode };
            db.Set<ProductPackage>().Add(row);
            await db.SaveChangesAsync(ct);
            await audit.Add(ctx.UserId(), "dist_package_added", "product", id, new { row.Unit, row.Factor });
            await tx.CommitAsync(ct);
            return Results.Created($"/api/distribution/products/{id}", new { row.Id, row.Unit, row.Name, row.Factor, row.Barcode });
        }).RequireAuthorization(p => p.RequireRole(Writers.Split(',')));

        api.MapGet("/price-lists", async (CashDb db, CancellationToken ct) =>
            Results.Ok(await db.Set<PriceList>().AsNoTracking().OrderBy(x => x.Code).Select(x => new { x.Id, x.Code, x.Name, x.Kind, x.Active }).ToListAsync(ct)))
            .RequireAuthorization(p => p.RequireRole(CatalogReaders.Split(',')));
        api.MapPost("/price-lists", async (PriceListInput x, CashDb db, Audit audit, HttpContext ctx) =>
        {
            var ct = ctx.RequestAborted;
            var code = Code(x.Code);
            if (x.Kind is not ("purchase" or "sale")) throw new BusinessException("Выберите вид прайс-листа: закупочный или отпускной.", 400);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await Lock(db, "dist-pricelist:" + code, ct);
            if (await db.Set<PriceList>().AnyAsync(p => p.Code == code, ct)) throw new BusinessException("Прайс-лист с таким кодом уже существует.", 409);
            var row = new PriceList { Code = code, Name = Name(x.Name, 120), Kind = x.Kind, Active = x.Active ?? true };
            db.Set<PriceList>().Add(row);
            await db.SaveChangesAsync(ct);
            await audit.Add(ctx.UserId(), "dist_price_list_saved", "price_list", row.Id, new { row.Code, row.Kind });
            await tx.CommitAsync(ct);
            return Results.Created($"/api/distribution/price-lists/{row.Id}", new { row.Id, row.Code, row.Name, row.Kind, row.Active });
        }).RequireAuthorization(p => p.RequireRole(Writers.Split(',')));
        // История цен только дополняется: новая цена действует с даты, старые строки не меняются (триггер в БД).
        api.MapPost("/prices", async (ProductPriceInput x, CashDb db, Audit audit, HttpContext ctx) =>
        {
            var ct = ctx.RequestAborted;
            if (!Money.IsValid(x.Price) || x.ValidFrom == DateOnly.MinValue || x.ValidFrom < Local.Today.AddYears(-5) || x.ValidFrom > Local.Today.AddYears(1))
                throw new BusinessException("Проверьте цену и дату начала действия.", 400);
            if (!await db.Set<PriceList>().AnyAsync(p => p.Id == x.PriceListId && p.Active, ct) || !await db.Set<Product>().AnyAsync(p => p.Id == x.ProductId, ct))
                throw new BusinessException("Прайс-лист или товар не найден.", 400);
            var row = new ProductPrice { PriceListId = x.PriceListId, ProductId = x.ProductId, Price = x.Price, ValidFrom = x.ValidFrom, CreatedBy = ctx.UserId() };
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            db.Set<ProductPrice>().Add(row);
            await db.SaveChangesAsync(ct);
            await audit.Add(ctx.UserId(), "dist_price_set", "product", x.ProductId, new { x.PriceListId, x.Price, x.ValidFrom });
            await tx.CommitAsync(ct);
            return Results.Created($"/api/distribution/products/{x.ProductId}/prices", new { row.Id, row.PriceListId, row.ProductId, row.Price, row.ValidFrom });
        }).RequireAuthorization(p => p.RequireRole(Writers.Split(',')));
        api.MapGet("/products/{id:long}/prices", async (long id, CashDb db, CancellationToken ct) =>
            Results.Ok(await db.Set<ProductPrice>().AsNoTracking().Where(p => p.ProductId == id).OrderByDescending(p => p.ValidFrom).ThenByDescending(p => p.Id)
                .Select(p => new { p.Id, p.PriceListId, priceList = p.PriceList.Name, kind = p.PriceList.Kind, p.Price, p.ValidFrom, p.CreatedAt }).ToListAsync(ct)))
            .RequireAuthorization(p => p.RequireRole(CatalogReaders.Split(',')));
        api.MapGet("/prices/current", async (long priceListId, DateOnly? date, CashDb db, CancellationToken ct) =>
        {
            var on = date ?? Local.Today;
            var rows = await db.Set<ProductPrice>().AsNoTracking().Where(p => p.PriceListId == priceListId && p.ValidFrom <= on)
                .GroupBy(p => p.ProductId).Select(g => g.OrderByDescending(p => p.ValidFrom).ThenByDescending(p => p.Id).First()).ToListAsync(ct);
            return Results.Ok(rows.Select(p => new { p.ProductId, p.Price, p.ValidFrom }));
        }).RequireAuthorization(p => p.RequireRole(CatalogReaders.Split(',')));
    }

    static async Task<IResult> SaveManufacturer(long? id, ManufacturerInput x, CashDb db, Audit audit, HttpContext ctx)
    {
        var ct = ctx.RequestAborted;
        var name = Name(x.Name);
        var country = Optional(x.Country, 80);
        if (x.CounterpartyId is { } party && !await db.Counterparties.AnyAsync(c => c.Id == party, ct)) throw new BusinessException("Контрагент не найден.", 400);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await Lock(db, "dist-manufacturer:" + name.ToUpperInvariant(), ct);
        if (await db.Set<Manufacturer>().AnyAsync(m => m.Id != id && m.Name.ToUpper() == name.ToUpper(), ct)) throw new BusinessException("Производитель с таким названием уже существует.", 409);
        var row = id is null ? new Manufacturer() : await db.Set<Manufacturer>().FindAsync([id.Value], ct);
        if (row is null) return Results.NotFound();
        (row.Name, row.Country, row.CounterpartyId) = (name, country, x.CounterpartyId);
        if (x.Active is { } active) row.Active = active;
        if (id is null) db.Set<Manufacturer>().Add(row);
        await db.SaveChangesAsync(ct);
        await audit.Add(ctx.UserId(), "dist_manufacturer_saved", "manufacturer", row.Id, new { row.Name, row.Country, row.CounterpartyId, row.Active });
        await tx.CommitAsync(ct);
        return Results.Ok(new { row.Id, row.Name, row.Country, row.CounterpartyId, row.Active });
    }

    static async Task<IResult> SaveBrand(long? id, BrandInput x, CashDb db, Audit audit, HttpContext ctx)
    {
        var ct = ctx.RequestAborted;
        var name = Name(x.Name, 120);
        if (x.ManufacturerId is { } maker && !await db.Set<Manufacturer>().AnyAsync(m => m.Id == maker, ct)) throw new BusinessException("Производитель не найден.", 400);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await Lock(db, "dist-brand:" + name.ToUpperInvariant(), ct);
        if (await db.Set<Brand>().AnyAsync(b => b.Id != id && b.Name.ToUpper() == name.ToUpper(), ct)) throw new BusinessException("Бренд с таким названием уже существует.", 409);
        var row = id is null ? new Brand() : await db.Set<Brand>().FindAsync([id.Value], ct);
        if (row is null) return Results.NotFound();
        (row.Name, row.ManufacturerId) = (name, x.ManufacturerId);
        if (x.Active is { } active) row.Active = active;
        if (id is null) db.Set<Brand>().Add(row);
        await db.SaveChangesAsync(ct);
        await audit.Add(ctx.UserId(), "dist_brand_saved", "brand", row.Id, new { row.Name, row.ManufacturerId, row.Active });
        await tx.CommitAsync(ct);
        return Results.Ok(new { row.Id, row.Name, row.ManufacturerId, row.Active });
    }
}
