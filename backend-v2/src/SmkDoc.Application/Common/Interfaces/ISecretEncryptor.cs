namespace SmkDoc.Application.Common.Interfaces;

public interface ISecretEncryptor
{
    string Encrypt(string plaintext);

    string Decrypt(string cipherText);
}
