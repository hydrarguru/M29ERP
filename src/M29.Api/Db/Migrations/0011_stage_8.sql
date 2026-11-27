ALTER TABLE board_columns
    ADD COLUMN is_done BOOLEAN NOT NULL DEFAULT FALSE,
    ADD COLUMN is_approved BOOLEAN NOT NULL DEFAULT FALSE,
    ADD COLUMN approved_flag TINYINT AS (IF(is_approved, 1, NULL)) PERSISTENT,
    ADD UNIQUE KEY uq_board_columns_one_approved (approved_flag);

UPDATE board_columns SET is_approved = TRUE WHERE name = 'Godkänd';
UPDATE board_columns SET is_done = TRUE WHERE name IN ('Levererad', 'Fakturerad');

ALTER TABLE offers
    ADD COLUMN valid_days INT NOT NULL DEFAULT 30,
    ADD COLUMN payment_days INT NOT NULL DEFAULT 30;
