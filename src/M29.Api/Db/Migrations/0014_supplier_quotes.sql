CREATE TABLE supplier_quotes (
    id INT AUTO_INCREMENT PRIMARY KEY,
    job_id INT NOT NULL,
    supplier VARCHAR(200) NOT NULL,
    amount DECIMAL(12, 2) NOT NULL,
    valid_until DATE NULL,
    file_name VARCHAR(255) NULL,
    note VARCHAR(500) NULL,
    created_by INT NOT NULL,
    created_at DATETIME(6) NOT NULL,
    version INT NOT NULL DEFAULT 1,
    KEY ix_supplier_quotes_job (job_id),
    CONSTRAINT fk_supplier_quotes_job FOREIGN KEY (job_id) REFERENCES jobs (id),
    CONSTRAINT fk_supplier_quotes_user FOREIGN KEY (created_by) REFERENCES users (id)
) DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_swedish_ci;

ALTER TABLE offer_rows
    ADD COLUMN supplier_quote_id INT NULL,
    ADD CONSTRAINT fk_offer_rows_supplier_quote FOREIGN KEY (supplier_quote_id) REFERENCES supplier_quotes (id) ON DELETE SET NULL;
