-- Rollback: 20261130_01_link_inb_tk202611300001.sql
-- Ticket: TK202611300001
-- ข้ามด้วย NOTICE ถ้าไม่มีตารางสำรอง

DO $$
BEGIN
    IF to_regclass('public.bak_tk202611300001_plan_gem') IS NULL
       OR to_regclass('public.tbt_production_plan_gem_return') IS NULL THEN
        RAISE NOTICE 'TK202611300001: backup or history table not found — skipped';
        RETURN;
    END IF;

    UPDATE tbt_production_plan_status_detail_gem t
    SET is_active = true
    FROM bak_tk202611300001_plan_gem b
    WHERE t.production_plan_id = b.production_plan_id AND t.item_no = b.item_no;

    DELETE FROM tbt_production_plan_gem_return
    WHERE remark = 'TK202611300001 data fix: รับคืนผ่านหน้ารับเข้าคลัง'
      AND mode = 'LINK_EXISTING'
      AND (production_plan_id, item_no) IN (SELECT production_plan_id, item_no FROM bak_tk202611300001_plan_gem);
END $$;
