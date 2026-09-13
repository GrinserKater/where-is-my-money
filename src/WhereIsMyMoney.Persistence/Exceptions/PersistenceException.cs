namespace WhereIsMyMoney.Persistence.Exceptions;

public class PersistenceException(string message, Exception? inner = null)
    : Exception(message, inner);
