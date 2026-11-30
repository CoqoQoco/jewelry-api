-- =============================================
-- Migration: เอาพลอย VS1GR09 ออกจากใบงาน 6911008-9 / 6911008-10 ที่รับคืนผ่านหน้ารับเข้าคลังไปแล้ว
-- Date: 2026-11-30
-- Ticket: TK202611300001
-- Description: ใบงานทั้งสองถูกเบิกพลอยด้วย PIO261127030 แต่ช่างคืนผ่านหน้ารับเข้าคลัง (INB261127002 / INB261127003)
--              แถวพลอยจึงยังค้างในใบงาน — สำรองแถวลง bak_tk202611300001_plan_gem, เพิ่มประวัติ LINK_EXISTING
--              ใน tbt_production_plan_gem_return แล้วปิดแถว (is_active=false) · ไม่แตะสต็อก
--              ใบงานสถานะ 100 (สำเร็จ) — SQL นี้ตั้งใจข้ามกฎของแอป
--              ข้ามด้วย NOTICE (ไม่ error) ถ้า INB type 3 ไม่ครบ 1 บรรทัด / ผูกไปแล้ว / แถวไม่ active / จำนวนหรือน้ำหนักไม่ตรง
-- ลำดับ deploy: รันก่อน deploy API · รันซ้ำได้ (idempotent)
-- Rollback: 20261130_01_link_inb_tk202611300001_rollback.sql
-- =============================================

DO $$
DECLARE
    v_pair   RECORD;
    v_lines  integer;
    v_line   RECORD;
    v_row    RECORD;
BEGIN
    IF to_regclass('public.tbt_production_plan_gem_return') IS NULL THEN
        RAISE NOTICE 'TK202611300001: tbt_production_plan_gem_return not found — skipped';
        RETURN;
    END IF;

    CREATE TABLE IF NOT EXISTS bak_tk202611300001_plan_gem AS
        SELECT * FROM tbt_production_plan_status_detail_gem WHERE false;

    FOR v_pair IN
        SELECT * FROM (VALUES
            (11796, 'G-11796-70261127001', 'VS1GR09', 60::numeric, 0.161::numeric, 'INB261127002'),
            (11797, 'G-11797-70261127001', 'VS1GR09', 20::numeric, 0.056::numeric, 'INB261127003')
        ) AS t(plan_id, item_no, gem_code, qty, weight, inb_running)
    LOOP
        SELECT COUNT(*) INTO v_lines
        FROM tbt_stock_gem_transection
        WHERE running = v_pair.inb_running AND code = v_pair.gem_code AND type = 3;

        IF v_lines <> 1 THEN
            RAISE NOTICE 'TK202611300001: expected exactly 1 type-3 line %/% but found % — skipped',
                v_pair.inb_running, v_pair.gem_code, v_lines;
            CONTINUE;
        END IF;

        SELECT id, running INTO v_line
        FROM tbt_stock_gem_transection
        WHERE running = v_pair.inb_running AND code = v_pair.gem_code AND type = 3;

        IF EXISTS (SELECT 1 FROM tbt_production_plan_gem_return WHERE inbound_transection_id = v_line.id) THEN
            RAISE NOTICE 'TK202611300001: % already linked — skipped', v_pair.inb_running;
            CONTINUE;
        END IF;

        SELECT * INTO v_row
        FROM tbt_production_plan_status_detail_gem
        WHERE production_plan_id = v_pair.plan_id AND item_no = v_pair.item_no;

        IF NOT FOUND OR v_row.is_active IS NOT TRUE
           OR v_row.gem_code <> v_pair.gem_code
           OR COALESCE(v_row.gem_qty, 0) <> v_pair.qty
           OR COALESCE(v_row.gem_weight, 0) <> v_pair.weight THEN
            RAISE NOTICE 'TK202611300001: plan % row % missing / inactive / qty-weight mismatch — skipped',
                v_pair.plan_id, v_pair.item_no;
            CONTINUE;
        END IF;

        INSERT INTO bak_tk202611300001_plan_gem
            SELECT * FROM tbt_production_plan_status_detail_gem
            WHERE production_plan_id = v_pair.plan_id AND item_no = v_pair.item_no;

        INSERT INTO tbt_production_plan_gem_return
            (production_plan_id, header_id, item_no, outbound_running, gem_code, return_qty, return_weight, mode,
             inbound_transection_id, inbound_running, reason, remark, create_by, create_date)
        VALUES
            (v_row.production_plan_id, v_row.header_id, v_row.item_no, v_row.outbound_running, v_row.gem_code,
             COALESCE(v_row.gem_qty, 0), COALESCE(v_row.gem_weight, 0), 'LINK_EXISTING',
             v_line.id, v_line.running, 'OTHER', 'TK202611300001 data fix: รับคืนผ่านหน้ารับเข้าคลัง', 'system', now());

        UPDATE tbt_production_plan_status_detail_gem
        SET is_active = false
        WHERE production_plan_id = v_pair.plan_id AND item_no = v_pair.item_no;

        RAISE NOTICE 'TK202611300001: linked % to plan %', v_pair.inb_running, v_pair.plan_id;
    END LOOP;
END $$;
