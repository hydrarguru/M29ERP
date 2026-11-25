CREATE TABLE job_mails (
    id INT AUTO_INCREMENT PRIMARY KEY,
    job_id INT NOT NULL,
    file_name VARCHAR(255) NOT NULL,
    subject VARCHAR(500) NOT NULL,
    sender VARCHAR(500) NOT NULL,
    sent_at DATETIME(6) NULL,
    UNIQUE KEY uq_job_mails_job_file (job_id, file_name),
    CONSTRAINT fk_job_mails_job FOREIGN KEY (job_id) REFERENCES jobs (id)
) DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_swedish_ci;
