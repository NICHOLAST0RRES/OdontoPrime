-- Roda só na primeira subida, com o volume vazio.
-- O banco da API (ProjetoClinica) já é criado pelo POSTGRES_DB do compose.
-- O worker tem banco próprio: ele não acessa os dados da clínica.
CREATE DATABASE notificacao;
