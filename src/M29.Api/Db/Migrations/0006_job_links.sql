CREATE TABLE job_links (
    id INT AUTO_INCREMENT PRIMARY KEY,
    job_id INT NOT NULL,
    url VARCHAR(2000) NOT NULL,
    description VARCHAR(200) NULL,
    created_at DATETIME(6) NOT NULL,
    KEY ix_job_links_job (job_id),
    CONSTRAINT fk_job_links_job FOREIGN KEY (job_id) REFERENCES jobs (id)
) DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_swedish_ci;
