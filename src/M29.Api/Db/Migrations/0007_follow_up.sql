CREATE TABLE job_extra_works (
    id INT AUTO_INCREMENT PRIMARY KEY,
    job_id INT NOT NULL,
    description VARCHAR(500) NOT NULL,
    hours DECIMAL(9, 2) NOT NULL,
    amount DECIMAL(12, 2) NOT NULL,
    status VARCHAR(20) NOT NULL DEFAULT 'Proposed',
    created_by INT NOT NULL,
    created_at DATETIME(6) NOT NULL,
    version INT NOT NULL DEFAULT 1,
    KEY ix_job_extra_works_job (job_id),
    CONSTRAINT fk_job_extra_works_job FOREIGN KEY (job_id) REFERENCES jobs (id),
    CONSTRAINT fk_job_extra_works_user FOREIGN KEY (created_by) REFERENCES users (id)
) DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_swedish_ci;

CREATE TABLE job_claims (
    id INT AUTO_INCREMENT PRIMARY KEY,
    job_id INT NOT NULL,
    description VARCHAR(500) NOT NULL,
    cause VARCHAR(500) NOT NULL,
    action VARCHAR(500) NULL,
    cost DECIMAL(12, 2) NOT NULL,
    created_by INT NOT NULL,
    created_at DATETIME(6) NOT NULL,
    version INT NOT NULL DEFAULT 1,
    KEY ix_job_claims_job (job_id),
    CONSTRAINT fk_job_claims_job FOREIGN KEY (job_id) REFERENCES jobs (id),
    CONSTRAINT fk_job_claims_user FOREIGN KEY (created_by) REFERENCES users (id)
) DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_swedish_ci;

CREATE TABLE job_status_entries (
    id INT AUTO_INCREMENT PRIMARY KEY,
    job_id INT NOT NULL,
    entry_date DATE NOT NULL,
    text TEXT NOT NULL,
    created_by INT NOT NULL,
    created_at DATETIME(6) NOT NULL,
    version INT NOT NULL DEFAULT 1,
    KEY ix_job_status_entries_job (job_id),
    CONSTRAINT fk_job_status_entries_job FOREIGN KEY (job_id) REFERENCES jobs (id),
    CONSTRAINT fk_job_status_entries_user FOREIGN KEY (created_by) REFERENCES users (id)
) DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_swedish_ci;

CREATE TABLE job_status_images (
    id INT AUTO_INCREMENT PRIMARY KEY,
    entry_id INT NOT NULL,
    file_name VARCHAR(255) NOT NULL,
    UNIQUE KEY uq_job_status_images_entry_file (entry_id, file_name),
    CONSTRAINT fk_job_status_images_entry FOREIGN KEY (entry_id) REFERENCES job_status_entries (id)
) DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_swedish_ci;
