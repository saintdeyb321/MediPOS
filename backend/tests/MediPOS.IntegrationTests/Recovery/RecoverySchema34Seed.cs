using Npgsql;

namespace MediPOS.IntegrationTests.Recovery;

// Shared by the disposable historical prefixes that support these schema-34 columns.
// Normal constraints and deferred triggers check the same original and compensating effects at commit.
internal static class RecoverySchema34Seed
{
    internal sealed record Tenant(Guid Id, Guid Owner, Guid Seller, Guid SellerMembership, Guid FirstBranch);

    internal static async Task<(Tenant First, Tenant Second)> SeedAsync(NpgsqlConnection connection, CancellationToken token,
        DateTimeOffset? businessTime = null)
    {
        var at = (businessTime ?? DateTimeOffset.UtcNow).AddMinutes(-5);
        await using var transaction = await connection.BeginTransactionAsync(token).ConfigureAwait(false);
        var first = await SeedTenantAsync(connection, transaction, at, token).ConfigureAwait(false);
        var second = await SeedTenantAsync(connection, transaction, at, token).ConfigureAwait(false);
        await transaction.CommitAsync(token).ConfigureAwait(false);
        return (first, second);
    }

    private static async Task<Tenant> SeedTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        DateTimeOffset at, CancellationToken token)
    {
        var tenant = new Tenant(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var entity = Guid.NewGuid();
        var category = Guid.NewGuid();
        var product = Guid.NewGuid();
        var unit = Guid.NewGuid();

        await ExecuteAsync(connection, transaction, """
            INSERT INTO tenants (tenant_id,trading_name,created_at) VALUES (@tenant,'Historical botica',@at);
            INSERT INTO users (id,google_subject,email,display_name,created_at)
            VALUES (@owner,@owner::text,@owner::text || '@example.test','Historical Owner',@at),
                   (@seller,@seller::text,@seller::text || '@example.test','Historical cashier',@at);
            INSERT INTO licenses (id,tenant_id,created_at,starts_at,expires_at,max_branches,status)
            VALUES (@license,@tenant,@at,@at,@at + interval '30 days',2,'trial');
            INSERT INTO legal_entities (id,tenant_id,legal_name,ruc,created_at)
            VALUES (@entity,@tenant,'Historical non-fiscal fixture','HISTORICAL-TEST',@at);
            INSERT INTO memberships (id,tenant_id,user_id,role,is_active,created_at)
            VALUES (@owner_membership,@tenant,@owner,'owner',true,@at),
                   (@seller_membership,@tenant,@seller,'cashier',true,@at);
            INSERT INTO categories (id,name,is_active,created_at)
            VALUES (@category,'Historical category ' || @category::text,true,@at);
            INSERT INTO business_products (id,tenant_id,internal_code,name,product_type,category_id,brand_or_laboratory,retail_price,wholesale_price,is_active,created_at)
            VALUES (@product,@tenant,'HIST-BASE','Historical product','retail',@category,'Historical brand',10,9,true,@at);
            INSERT INTO product_units (id,tenant_id,business_product_id,name,conversion_to_base,is_base_unit,is_active)
            VALUES (@unit,@tenant,@product,'Base',1,true,true),
                   (@fraction,@tenant,@product,'Fraction',0.5,false,true),
                   (@package,@tenant,@product,'Package',10,false,true);
            INSERT INTO tenant_commission_settings (tenant_id,is_enabled,updated_at,updated_by_actor_id)
            VALUES (@tenant,true,@at,@owner);
            """, token, ("tenant", tenant.Id), ("owner", tenant.Owner), ("seller", tenant.Seller), ("entity", entity),
            ("category", category), ("product", product), ("unit", unit),
            ("fraction", Guid.NewGuid()), ("package", Guid.NewGuid()), ("owner_membership", Guid.NewGuid()),
            ("seller_membership", tenant.SellerMembership), ("license", Guid.NewGuid()), ("at", at)).ConfigureAwait(false);

        var rule = Guid.NewGuid();
        await ExecuteAsync(connection, transaction, """
            INSERT INTO commission_rules (id,tenant_id,business_product_id,rule_type,value,is_active,valid_from,created_at,created_by_actor_id)
            VALUES (@rule,@tenant,@product,'fixed',1,true,@at,@at,@owner)
            """, token, ("rule", rule), ("tenant", tenant.Id), ("product", product), ("at", at), ("owner", tenant.Owner)).ConfigureAwait(false);
        await SeedBranchAsync(connection, transaction, tenant, tenant.FirstBranch, entity, product, unit, rule,
            at, false, token).ConfigureAwait(false);
        await SeedBranchAsync(connection, transaction, tenant, Guid.NewGuid(), entity, product, unit, rule,
            at, true, token).ConfigureAwait(false);
        return tenant;
    }

    private static Task SeedBranchAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Tenant tenant, Guid branch,
        Guid entity, Guid product, Guid unit, Guid rule, DateTimeOffset at, bool voided, CancellationToken token) =>
        ExecuteAsync(connection, transaction, """
            INSERT INTO branches (id,tenant_id,legal_entity_id,name,is_main_hub,created_at)
            VALUES (@branch,@tenant,@entity,CASE WHEN @voided THEN 'Historical second branch' ELSE 'Historical first branch' END,NOT @voided,@at);
            INSERT INTO membership_branches (tenant_id,membership_id,branch_id) VALUES (@tenant,@member,@branch);
            INSERT INTO purchases (id,tenant_id,branch_id,status,created_at,confirmed_at,created_by_actor_id,confirmed_by_actor_id,document_reference)
            VALUES (@purchase,@tenant,@branch,'confirmed',@at,@at,@owner,@owner,'Historical purchase');
            INSERT INTO purchase_lines (id,tenant_id,purchase_id,business_product_id,quantity,unit_name_snapshot,conversion_to_base_snapshot,base_quantity,unit_cost,expiration_date)
            VALUES (@purchase_line,@tenant,@purchase,@product,4,'Base',1,4,5,@expiration);
            INSERT INTO inventory_lots (id,tenant_id,branch_id,business_product_id,source_purchase_line_id,quantity_available_base,created_at,expiration_date)
            VALUES (@lot,@tenant,@branch,@product,@purchase_line,CASE WHEN @voided THEN 4 ELSE 3 END,@at,@expiration);
            INSERT INTO stock_movements (id,tenant_id,branch_id,business_product_id,inventory_lot_id,movement_type,quantity_delta_base,source_purchase_line_id,actor_id,occurred_at)
            VALUES (@receipt,@tenant,@branch,@product,@lot,'purchase_receipt',4,@purchase_line,@owner,@at);
            INSERT INTO cash_sessions (id,tenant_id,branch_id,membership_id,opening_amount,status,opened_at,opened_by_actor_id)
            VALUES (@cash,@tenant,@branch,@member,10,'open',@at,@seller);
            INSERT INTO sales (id,tenant_id,branch_id,seller_membership_id,cash_session_id,status,total_amount,created_at,updated_at)
            VALUES (@sale,@tenant,@branch,@member,@cash,'draft',10,@at,@at);
            INSERT INTO sale_lines (id,tenant_id,sale_id,business_product_id,product_unit_id_snapshot,product_name_snapshot,
                quantity,base_quantity,unit_name_snapshot,conversion_to_base_snapshot,price_kind,unit_price_snapshot,line_total)
            VALUES (@sale_line,@tenant,@sale,@product,@unit,'Historical product',1,1,'Base',1,'retail',10,10);
            UPDATE sales SET status='confirmed',confirmed_at=@sold,updated_at=@sold,commission_entry_count=1 WHERE id=@sale;
            INSERT INTO sale_payments (id,tenant_id,sale_id,method,amount)
            VALUES (@payment,@tenant,@sale,'cash',7),(@electronic,@tenant,@sale,'yape',3);
            INSERT INTO stock_movements (id,tenant_id,branch_id,business_product_id,inventory_lot_id,movement_type,quantity_delta_base,source_sale_line_id,actor_id,occurred_at)
            VALUES (@movement,@tenant,@branch,@product,@lot,'sale',-1,@sale_line,@seller,@sold);
            INSERT INTO commission_entries (id,tenant_id,sale_id,sale_line_id,seller_membership_id,business_product_id,commission_rule_id,
                entry_type,amount,rule_type_snapshot,rule_value_snapshot,occurred_at)
            VALUES (@commission,@tenant,@sale,@sale_line,@member,@product,@rule,'earned',1,'fixed',1,@sold);
            UPDATE sales SET status='voided',voided_at=@reversed,voided_by_actor_id=@owner,
                void_reason='Historical reversal',updated_at=@reversed WHERE id=@sale AND @voided;
            INSERT INTO sale_payment_reversals (id,tenant_id,sale_id,sale_payment_id,method,amount,actor_id,occurred_at)
            SELECT CASE WHEN id=@payment THEN @payment_reversal ELSE @electronic_reversal END,
                tenant_id,sale_id,id,method,amount,@owner,@reversed FROM sale_payments WHERE sale_id=@sale AND @voided;
            INSERT INTO stock_movements (id,tenant_id,branch_id,business_product_id,inventory_lot_id,movement_type,
                quantity_delta_base,source_sale_line_id,reverses_stock_movement_id,actor_id,occurred_at)
            SELECT @stock_reversal,@tenant,@branch,@product,@lot,'sale_reversal',1,@sale_line,@movement,@owner,@reversed WHERE @voided;
            INSERT INTO commission_entries (id,tenant_id,sale_id,sale_line_id,seller_membership_id,business_product_id,commission_rule_id,
                entry_type,amount,rule_type_snapshot,rule_value_snapshot,occurred_at,reverses_commission_entry_id)
            SELECT @commission_reversal,@tenant,@sale,@sale_line,@member,@product,@rule,'reversal',-1,'fixed',1,@reversed,@commission WHERE @voided;
            INSERT INTO audit_logs (id,tenant_id,actor_id,action,entity_type,entity_id,occurred_at,correlation_id)
            VALUES (@purchase_audit,@tenant,@owner,'purchase.confirmed','purchase',@purchase,@at,@correlation),
                   (@sale_audit,@tenant,@seller,'sale.confirmed','sale',@sale,@sold,@correlation),
                   (@cash_audit,@tenant,@seller,'cash_session.opened','cash_session',@cash,@at,@correlation);
            INSERT INTO audit_logs (id,tenant_id,actor_id,action,entity_type,entity_id,occurred_at,correlation_id)
            SELECT @void_audit,@tenant,@owner,'sale.voided','sale',@sale,@reversed,@correlation WHERE @voided;
            """, token, ("tenant", tenant.Id), ("owner", tenant.Owner), ("seller", tenant.Seller), ("member", tenant.SellerMembership),
            ("entity", entity), ("product", product), ("unit", unit), ("rule", rule), ("at", at), ("sold", at.AddMinutes(1)),
            ("reversed", at.AddMinutes(2)), ("voided", voided), ("branch", branch), ("expiration", DateOnly.FromDateTime(at.UtcDateTime).AddDays(30)), ("purchase", Guid.NewGuid()),
            ("purchase_line", Guid.NewGuid()), ("lot", Guid.NewGuid()), ("receipt", Guid.NewGuid()), ("cash", Guid.NewGuid()),
            ("sale", Guid.NewGuid()), ("sale_line", Guid.NewGuid()), ("payment", Guid.NewGuid()), ("electronic", Guid.NewGuid()),
            ("movement", Guid.NewGuid()), ("commission", Guid.NewGuid()), ("payment_reversal", Guid.NewGuid()),
            ("electronic_reversal", Guid.NewGuid()), ("stock_reversal", Guid.NewGuid()), ("commission_reversal", Guid.NewGuid()),
            ("purchase_audit", Guid.NewGuid()), ("sale_audit", Guid.NewGuid()), ("cash_audit", Guid.NewGuid()),
            ("void_audit", Guid.NewGuid()), ("correlation", Guid.NewGuid().ToString("N")));

    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql,
        CancellationToken token, params (string Name, object Value)[] values)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var (name, value) in values)
            command.Parameters.AddWithValue(name, value);
        await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
    }
}
