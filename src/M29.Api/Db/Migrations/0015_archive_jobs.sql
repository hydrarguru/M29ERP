ALTER TABLE jobs ADD COLUMN archived_at DATETIME(6) NULL;

CREATE TABLE deleted_job_numbers (
    customer_id INT NOT NULL,
    period CHAR(4) NOT NULL,
    seq INT NOT NULL,
    PRIMARY KEY (customer_id, period, seq)
) DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_swedish_ci;
