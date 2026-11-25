CREATE TABLE offers (
    id INT AUTO_INCREMENT PRIMARY KEY,
    job_id INT NOT NULL,
    version_no INT NOT NULL,
    status ENUM('Draft', 'Sent', 'Approved', 'Rejected') NOT NULL DEFAULT 'Draft',
    note TEXT NULL,
    created_at DATETIME(6) NOT NULL,
    sent_at DATETIME(6) NULL,
    version INT NOT NULL DEFAULT 1,
    approved_job_id INT AS (IF(status = 'Approved', job_id, NULL)) PERSISTENT,
    UNIQUE KEY uq_offers_job_version (job_id, version_no),
    UNIQUE KEY uq_offers_one_approved (approved_job_id),
    CONSTRAINT fk_offers_job FOREIGN KEY (job_id) REFERENCES jobs (id)
) DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_swedish_ci;

CREATE TABLE offer_rows (
    id INT AUTO_INCREMENT PRIMARY KEY,
    offer_id INT NOT NULL,
    position INT NOT NULL,
    kind ENUM('Material', 'Labour') NOT NULL,
    description VARCHAR(500) NOT NULL,
    quantity DECIMAL(12, 2) NOT NULL,
    price DECIMAL(12, 2) NOT NULL,
    markup_percent DECIMAL(7, 2) NOT NULL DEFAULT 0,
    CONSTRAINT fk_offer_rows_offer FOREIGN KEY (offer_id) REFERENCES offers (id) ON DELETE CASCADE
) DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_swedish_ci;
