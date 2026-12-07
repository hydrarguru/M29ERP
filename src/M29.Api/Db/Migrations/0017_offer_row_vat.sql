ALTER TABLE offer_rows ADD COLUMN vat_percent DECIMAL(5, 2) NOT NULL DEFAULT 25;

UPDATE offer_rows r JOIN offers o ON o.id = r.offer_id SET r.vat_percent = o.vat_percent;
