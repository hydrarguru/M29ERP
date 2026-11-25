CREATE TABLE time_entries (
    id INT AUTO_INCREMENT PRIMARY KEY,
    user_id INT NOT NULL,
    job_id INT NOT NULL,
    work_date DATE NOT NULL,
    hours DECIMAL(4, 2) NOT NULL,
    activity VARCHAR(100) NOT NULL,
    comment TEXT NULL,
    created_at DATETIME(6) NOT NULL,
    version INT NOT NULL DEFAULT 1,
    KEY ix_time_entries_job (job_id),
    KEY ix_time_entries_user_date (user_id, work_date),
    CONSTRAINT fk_time_entries_user FOREIGN KEY (user_id) REFERENCES users (id),
    CONSTRAINT fk_time_entries_job FOREIGN KEY (job_id) REFERENCES jobs (id)
) DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_swedish_ci;
